"""道家攻击透明序列图。运行 python art-src/fx/dangmo.py，需 Pillow、NumPy。"""
from math import cos, sin, pi, tau
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
SS = 3
GOLD, ROSE, VIOLET, ICE = (255, 187, 39), (211, 37, 253), (76, 17, 234), (83, 158, 255)
WHITE, PINK = (255, 241, 216), (208, 126, 255)


def clamp(x):
    return max(0, min(1, x))


def ease(x):
    return 1 - (1 - clamp(x)) ** 3


class Light:
    """将线条与辉光分开累积，再按峰值生成直通透明度，供普通 alpha 混合。"""
    def __init__(self, w, h):
        self.size = w, h
        self.canvas = Image.new('RGB', (w * SS, h * SS))
        self.draw = ImageDraw.Draw(self.canvas, 'RGBA')

    def stroke(self, path, rgb, width=1, strength=1):
        if strength <= 0 or width <= 0:
            return
        points = [(round(x * SS), round(y * SS)) for x, y in path]
        self.draw.line(points, (*rgb, round(255 * clamp(strength))), max(1, round(width * SS)), joint='curve')

    def star(self, x, y, r, color, a=1):
        for dx, dy in ((r, 0), (0, r * 1.36)):
            for k in range(4):
                l = 1 - k * .275
                self.stroke([(x - dx * l, y - dy * l), (x + dx * l, y + dy * l)],
                            color, r * (.034 + k * k * .018), a * (.46 + k * .15))
        self.stroke([(x, y - r * .28), (x, y + r * .28)], WHITE, r * .27, a)

    def finish(self, alpha):
        base = self.canvas.resize(self.size, Image.Resampling.LANCZOS)
        light = np.asarray(base, np.float32) * .96
        for radius, gain in ((1.5, .73), (5, .9), (14, 1.35)):
            light += np.asarray(base.filter(ImageFilter.GaussianBlur(radius)), np.float32) * gain * (.79, .56, .93)
        peak = np.maximum(1, light.max(axis=2, keepdims=True))
        rgb = np.minimum(255, light * (255 / np.minimum(peak, 255 + .51 * np.maximum(0, peak - 255))))
        # 保留星点和弦光最亮处的暖白色，让金边在浅色地面也能辨认。
        core = np.clip((np.asarray(base, np.float32)[:, :, 1:2] - 100) / 155, 0, 1)
        rgb += (255 - rgb) * core * (.9, .74, .34)
        mask = np.minimum(255, peak * 1.17) * alpha
        mask[mask < 3] = 0
        return Image.fromarray(np.concatenate([rgb, mask], axis=2).astype('uint8'))


    def shard(self, x, y, angle, r, color, width=.18, alpha=1):
        # 有厚度的晶片，背光面暗，受光面近白。
        if r < 1 or alpha <= 0:
            return
        c, s = cos(angle) * r, sin(angle) * r
        tip, base = (x + c, y + s), (x - .45 * c, y - .45 * s)
        for sign, tint in [(-1, (53, 9, 151)), (1, color)]:
            edge = (x - sign * width * s, y + sign * width * c)
            self.draw.polygon([(int(px * SS), int(py * SS)) for px, py in (tip, edge, base)],
                              (*tint, round(255 * clamp(alpha))))
            self.stroke([base, edge, tip], color, 1.2, alpha)
        self.stroke([tip, (x, y)], WHITE, 1.05, alpha)


def smooth(v):
    f = np.clip(v, 0, 1)
    return f * f * (3 - 2 * f)


def turbulence():
    # 连续的多尺度噪声向上卷动。相邻帧共用同一个场，避免烟雾随机跳动。
    rng = np.random.default_rng(2817)
    grid = np.zeros((900, 480), np.float32)
    for pitch, strength in [(73, 1), (34, .6), (16, .32), (7, .17), (3, .09)]:
        src = rng.standard_normal((900 // pitch, 480 // pitch)).astype('float32')
        grid += np.asarray(Image.fromarray(src).resize((480, 900), Image.Resampling.BICUBIC)) * strength
    return grid


NOISE = turbulence()
Y, X = np.indices((384, 480), dtype=np.float32)
BORDER = smooth(np.minimum.reduce((X, Y, 479 - X, 383 - Y)) / 14)


def rgba(rgb, alpha):
    data = np.empty(alpha.shape + (4,), np.uint8)
    data[:, :, :3] = np.clip(rgb, 0, 255)
    data[:, :, 3] = np.clip(alpha * 255, 0, 255)
    return Image.fromarray(data)


def fire(t, noise):
    # 地裂向上喷出紫焰，先露出暗芯，再沿火舌边缘发光。
    h = 350 - Y
    rise = ease(t / .34)
    burst = clamp(1 - abs(t - .235) / .20)
    drain = clamp((1.12 - t) * 2.5)
    width = (46 + 68 * burst + 19 * rise) * drain
    axis = 285 - .12 * h + 19 * np.sin(h * .031 + t * 9)
    density = 1 - np.abs(X - axis + 22 * noise) / (width + 1)
    height = 125 + 200 * burst + 25 * rise
    d = density + .31 * noise - (h / height) ** 2 * .88
    d -= (1 - smooth((rise * 382 - h + 6) / 63)) * 2
    contour = np.exp(-np.square((d - .12) * 6.5))
    core = smooth(d * 1.9)
    heat = np.clip((.58 * core + .93 * contour + .16 * noise) * (1.32 - h / 385), 0, 1.6)
    color = np.stack([33 + 105 * heat ** 2, 6 + 44 * heat ** 3, 84 + 208 * heat], axis=2)
    alpha = smooth((d + .35) * 2) * smooth((h + 22 + noise * 4) / 32)
    return rgba(color, alpha * BORDER * drain * (.57 + .43 * burst))


def spirit(t, poses, front):
    # 使用战斗时钟的秒数。先由下而上凝影，再从烟尾向发梢烧散。
    t *= 1.2
    phase = round(t * 363)
    noise = NOISE[phase:phase + 384]
    layer = fire(t, noise)
    fx = Light(480, 384)
    rng = Random(317)
    pressure = clamp(1 - abs(t - .22) / .22)
    glow = clamp(t * 15) * clamp((.89 - t) * 3.4)

    # 施法者身后的不规则地裂与由地面上升的火星。
    for i in range(9):
        a = rng.uniform(-.38, .38)
        length = rng.uniform(74, 174) * ease(t * 6) * (-1 if i % 2 else 1)
        crack = []
        for j in range(12):
            v = j / 11
            crack.append((277 + v * length, 335 - abs(length) * a * v * .6 + rng.uniform(-5, 5)))
        fx.stroke(crack, VIOLET, 5, glow * .82)
        fx.stroke(crack, PINK, 1.4, glow)
        fx.stroke(crack[:6], WHITE, 1.2, glow)
    for i in range(124):
        f = (rng.random() + t * rng.uniform(1.1, 2.6)) % 1
        x = 280 + rng.uniform(-155, 159) + 11 * sin(f * 5 + i)
        y = 333 - f * ease(t * 4) * rng.uniform(80, 310)
        span = rng.uniform(8, 65) * (.35 + pressure) * (1 - f)
        a = glow * sin(pi * f)
        fx.stroke([(x + 5, y + span), (x, y)], VIOLET if i % 3 else ICE, 2.3, a)
        fx.stroke([(x + 1, y + span * .23), (x, y)], WHITE, 1.3, a)
    layer.alpha_composite(fx.finish(1))

    # 不改变角色骨骼比例，四个姿势各自有不同的重心和手掌落点。
    frame = 0 if t < .40 else 1 if t < .56 else 2 if t < .80 else 3
    dx = round(29 + 6 * sin(9 * t) - 21 * ease((t - .53) / .10) + 8 * ease((t - .73) / .17))
    dy = round(45 + 74 * (1 - ease(t / .4)) - 18 * sin(min(1, t / .62) * pi / 2)
               - 19 * ease((t - .84) / .36))
    body = Image.new('RGBA', layer.size)
    body.alpha_composite(poses[frame], (dx, dy))
    pixels = np.asarray(body, dtype=np.float32)
    mask = pixels[:, :, 3] / 255
    cut = Y + 29 * noise - (429 - 477 * smooth((t - .055) / .31))
    dissolve = 457 - 578 * smooth((t - .78) / .41) - Y + noise * 54
    reveal = smooth(np.minimum(cut, dissolve) / 28)
    edge = mask * np.exp(-np.square((np.minimum(cut, dissolve) - 23) / 19))
    # 暗色剪影与亮边先出现，随后才显出发丝和铠甲。
    light = smooth((t - .27) / .16)
    tint = np.array([.18, .045, .38], np.float32)
    rgb = pixels[:, :, :3] * (tint + light * (1 - tint))
    rgb += edge[:, :, None] * [246, 173, 255]
    alpha = mask * reveal * (.91 + .09 * light)
    halo = Image.fromarray((alpha * 255).astype('uint8'))
    halo = np.asarray(halo.filter(ImageFilter.GaussianBlur(5)), dtype=np.float32) / 255
    rim = (halo - alpha).clip(0, 1)
    layer.alpha_composite(rgba([138, 51, 255], smooth(rim * 2.8) * .82))
    layer.alpha_composite(rgba([239, 188, 255], smooth(rim * 3.9) * clamp(1.9 - t * 3.3)))
    layer.alpha_composite(rgba(rgb, alpha))

    fx = Light(480, 384)
    # 在掌间收束亮丝，推掌的一刻迸发短闪，能量不跨过战场。
    palms = [(315, 241), (231, 350), (168, 382), (215, 360)] if front else [
        (177, 137), (145, 142), (112, 78), (183, 130)]
    px, py = (v * 448 / 768 for v in palms[frame])
    px += dx
    py += dy
    charge = clamp((t - .29) / .21) * clamp((.61 - t) / .075)
    flash = clamp(1 - abs(t - .573) / .125)
    for i in range(16):
        a = i * 2.4 + t * 10
        arc = []
        for j in range(26):
            q = j / 25
            r = (6 + 86 * q) * (.65 + .3 * sin(i * 1.7))
            arc.append((px + cos(a + q) * r, py + sin(a + q) * r))
        fx.stroke(arc, ICE if i % 3 else PINK, 1.25, charge)
        fx.shard(*arc[-1], a + 1, 7, PINK, alpha=charge)
    if flash:
        for i in range(32):
            a = rng.random() * tau
            r = rng.uniform(36, 90) * flash
            end = (px + cos(a) * r, py + sin(a) * r)
            fx.shard(px + .22 * (end[0] - px), py + .22 * (end[1] - py), a, .72 * r,
                     VIOLET if i % 3 else PINK, .055, flash)
    fx.star(px, py, 19 * charge + 45 * flash, WHITE, max(charge, flash))
    # 一缕缕紫焰从烟尾上扬，收势时身体化为同方向飘散的碎片。
    for i in range(11):
        path = []
        for j in range(35):
            v = j / 34
            x = 286 + (i - 5) * 17 * (1 + .34 * v) + 18 * sin(i + v * 4 + t * 13)
            path.append((x, 335 - v * (73 + 37 * sin(i * 13 + t * 14))))
        fx.stroke(path, VIOLET, 5, .68 * glow)
        fx.stroke(path[6:28], PINK, 1.35, .82 * glow)
    for i in range(200):
        y, x = rng.randrange(58, 332), rng.randrange(102, 464)
        if mask[y, x] < .24:
            continue
        age = clamp((t - .80) / .30 + (y - 240) / 530)
        a = sin(age * pi) * clamp((1.2 - t) * 10)
        fx.shard(x + age * rng.uniform(0, 45), y - age * rng.uniform(15, 98), -1.15 + age * 2,
                 rng.uniform(4, 17) * a, ICE if i % 3 else PINK, alpha=a)
    layer.alpha_composite(fx.finish(1))
    return layer


def hit(t):
    # 一次冲击分三拍：白热裂光，斜向紫晶破裂，碎屑受重力下坠。
    x, y = 188, 176
    fx = Light(376, 352)
    rng = Random(153)
    flash = clamp(1 - t * 3.5)
    burst = ease((t - .055) / .43)
    decay = clamp((1 - t) * 1.7)
    # 压住前两帧的爆点，击退时让出人物轮廓。
    for i in range(46):
        a = rng.uniform(-pi, pi)
        length = rng.uniform(54, 144) * (1 - .22 * abs(sin(a)))
        r = length * (.45 + .55 * burst)
        c, s = cos(a), sin(a)
        color = [VIOLET, ROSE, ICE, PINK][i % 4]
        fx.shard(x + c * r * .33, y + s * r * .33, a, r * .75, color,
                 rng.uniform(.022, .15), clamp(1 - t * 2.6))
        fx.stroke([(x, y), (x + c * r, y + s * r)], WHITE, 1.4, flash)
    for i in range(36):
        a = rng.uniform(0, tau)
        r = rng.uniform(67, 156) * (.23 + .77 * ease(t / rng.uniform(.51, 1.1)))
        px, py = x + r * cos(a), y + .77 * r * sin(a) + 47 * t ** 2
        fx.shard(px, py, a + sin(i) * t * 3.7, rng.uniform(11, 42) * decay,
                 ICE if i % 3 else PINK, .23, decay)
    # 三道分叉裂痕沿受力方向错开撕裂。
    for i in range(3):
        angle = .99 + (i - 1) * .21
        path = []
        for j in range(-8, 9):
            r = (j / 8) * (152 - 17 * i) * (1 - .36 * t)
            path.append((x + r * cos(angle) + 26 * (i - 1) + rng.uniform(-5, 5), y + r * sin(angle)))
        for width, color in [(17, VIOLET), (9, ROSE), (4, PINK), (1.7, WHITE)]:
            fx.stroke(path, color, width, clamp(1.2 - 3.1 * t))
    for i in range(104):
        a = rng.random() * tau
        f = ease((t + .02) / rng.uniform(.48, 1.24))
        r = rng.uniform(68, 166) * f
        px, py = x + r * cos(a), y + r * .82 * sin(a) - 28 * t + 48 * t ** 2
        fx.star(px, py, rng.uniform(1, 7) * (.7 + .3 * sin(16 * t + a)), GOLD if i % 2 else ICE, decay)
    for i in range(7):
        size = (148 - i * 18) * flash
        fx.stroke([(x - size, y + size * .21), (x + size, y - size * .21)],
                  WHITE, 1.6 + i * 3, flash)
    fx.star(x, y, 62 * flash + 3, WHITE)
    return fx.finish(clamp((1 - t) * 3))


def bake(render, columns, rows, name=None):
    name = 'fx_dangmo_' + (name or render.__name__)
    for i in range(columns * rows):
        frame = render(i / (columns * rows))
        w, h = frame.size
        if i == 0:
            atlas = Image.new('RGBA', (columns * w, rows * h))
        # 边界归零，避免双线性采样渗入相邻帧。
        margin = BORDER if render.__name__ != 'hit' else BORDER[:h, :w] * smooth((h - 1 - Y[:h, :w]) / 10) * smooth((w - 1 - X[:h, :w]) / 10)
        frame.putalpha(Image.fromarray((np.asarray(frame.getchannel('A')) * margin).astype('uint8')))
        atlas.paste(frame, (i % columns * w, i // columns * h))
    web = ROOT / 'assets' / (name + '.webp')
    atlas.save(web, quality=91, method=4)
    with Image.open(web) as decoded:
        decoded.save(ROOT / 'unity/Assets/Resources/GuiQin/Art' / (name + '.png'))


def summon(key, path):
    with Image.open(ROOT / path) as source:
        poses = [source.crop((x, y, x + 768, y + 512)).resize((448, 299), Image.Resampling.LANCZOS)
                 for y in (0, 512) for x in (0, 768)]
    bake(lambda t: spirit(t, poses, key == 'front'), 6, 6, key)


if __name__ == '__main__':
    summon('spirit', 'art-src/fx/dao-back.png')
    summon('front', 'art-src/fx/dao-front.png')
    bake(hit, 5, 4)
