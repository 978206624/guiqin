# 道家、墨家行走：GIF 取一个完整周期，末格为停步姿势。
# size = [每格宽, 每格高, 头部中心在格内的 x, 帧数, 帧率]：第 5 项帧率让引擎按 GIF 原速播放。
# 用法：python build_full.py            → out/full/ 下出表和预览；加 --install 再写进 assets/ 与 js/assets.js
import os, sys, re, json
import numpy as np
from PIL import Image
from scipy import ndimage
import build8

D = build8.D; R = os.path.abspath(D + '/../..'); OUT = D + '/out/full'; os.makedirs(OUT, exist_ok=True)
FPS = 10
CYCLE = {
    'f': ('front', range(12, 28)),
    'b': ('back', range(3, 19)),
}
# 道家男角色的正背面步态周期不同，最后一项是原 GIF 中的收脚帧（从 0 起）。
MALE_CYCLE = {
    'f': ('front_m', range(8, 25), 18),
    'b': ('back_m', range(0, 16), 0),
}
MO_F_CYCLE = {
    'f': ('../mojia/front_f', range(10, 25), 15),
    'b': ('../mojia/back_f', range(8, 25), 24),
}
KEYS = ['dao_ty', 'dao_qm', 'dao_dz']        # 道家女三套形象共用同一套行走图（与现有 assets 一致）

def key_full(p):
    a = np.array(build8.key(Image.open(p).convert('RGB')))
    al = a[..., 3].astype(np.float32)
    rgb = np.array(Image.open(p).convert('RGB')).astype(np.int16)
    m = rgb[..., 1] - np.maximum(rgb[..., 0], rgb[..., 2])
    ys = np.nonzero((al > 40).any(1))[0]; y0, y1 = ys.min(), ys.max()
    band = slice(y1 - int((y1 - y0) * 0.06), None)           # 脚下投影：最下 6% 里仍偏绿的像素去掉
    sub = al[band]; sub[m[band] > 20] = 0; al[band] = sub
    al[al <= 40] = 0
    lab, n = ndimage.label(al > 0)
    if n:
        sz = ndimage.sum(np.ones_like(al), lab, range(1, n + 1)); keep = np.argmax(sz) + 1
        al[np.isin(lab, np.nonzero(sz < 400)[0] + 1) & (lab != keep)] = 0
    a[..., 3] = al.astype(np.uint8)
    return Image.fromarray(a, 'RGBA')

def gif_frame(im, mo_dir=None):
    rgb = np.asarray(im.convert('RGB'), dtype=np.int16)
    if mo_dir:
        # 墨家女的正面为灰褐渐变、背面为深灰。用亮度和色差分开底色、投影与暗红发丝、靴子。
        r, g, b = rgb.transpose(2, 0, 1)
        if mo_dir == 'f':
            fg = (r - g > 20) | (b - g > 7) | (g - b > 18) | (g > 104) | (g < 58)
        else:
            fg = (r - g > 14) | (b - g > 6) | (g - b > 14) | (g > 55) | (g < 24)
    else:
        fg = np.abs(rgb - rgb[0, 0]).max(axis=2) > 23
    labels, _ = ndimage.label(fg, structure=np.ones((3, 3)))
    keep = np.bincount(labels.ravel()) >= (300 if mo_dir else 40)
    keep[0] = False
    mask = ndimage.binary_closing(keep[labels])
    holes, _ = ndimage.label(~mask)
    mask |= np.bincount(holes.ravel())[holes] < 80
    rgba = im.convert('RGBA')
    rgba.putalpha(Image.fromarray(mask.astype(np.uint8) * 255))
    return rgba

def align_walk(sh, size, idle, idle_size):
    # 头顶 32 像素避开两侧飘带。行走取周期中位数，待机保留双脚锚点。
    def crown_x(im):
        mask = np.asarray(im.getchannel('A')) > 128
        y = np.nonzero(mask.any(axis=1))[0][0]
        return np.nonzero(mask[y:y + 32])[1].mean() / 2
    w = int(size[0] * 2)
    centers = [crown_x(sh.crop((i * w, 0, (i + 1) * w, sh.height))) for i in range(size[3])]
    first = idle.crop((0, 0, int(idle_size[0] * 2), int(idle_size[1] * 2)))
    size[2] = round(float(np.median(centers) - crown_x(first) + idle_size[2]), 2)

def sheet(d, idx, idle_info=None, stand_idx=None, mo_dir=None):
    ims = []
    with Image.open(f'{D}/{d}.gif') as gif:
        for i in idx:
            gif.seek(i)
            ims.append(gif_frame(gif, mo_dir))
    if stand_idx is not None:
        # 用同一段 GIF 的收脚姿势停步，循环从这帧起步。
        start = idx.index(stand_idx)
        ims = ims[start:] + ims[:start]
        idle = ims[0]
    else:
        src = 'f2' if d == 'front' else 'f1'
        idle = key_full(f'{D}/video_in/{src}/001.png')
    # 按行走的中位身高、头部中心和落脚基线对齐。
    idle = idle.crop(idle.getchannel('A').getbbox())
    boxes = [im.getchannel('A').getbbox() for im in ims]
    height = round(np.median([b[3] - b[1] for b in boxes]))
    idle = idle.resize((round(idle.width * height / idle.height), height), Image.LANCZOS)
    def crown(im, y):
        top = im.getchannel('A').crop((0, y, im.width, y + height // 8))
        return np.nonzero(np.asarray(top) > 128)[1].mean()
    center = np.median([crown(im, b[1]) for im, b in zip(ims, boxes)])
    stand = Image.new('RGBA', ims[0].size)
    stand.paste(idle, (round(center - crown(idle, 0)), max(b[3] for b in boxes) - height))
    ims.append(stand)
    als = [np.array(im.getchannel('A')) > 40 for im in ims]
    bbs = [im.getchannel('A').point(lambda v: 255 if v > 40 else 0).getbbox() for im in ims]
    x0 = min(b[0] for b in bbs); y0 = min(b[1] for b in bbs); x1 = max(b[2] for b in bbs); y1 = max(b[3] for b in bbs)
    hs = [b[3] - b[1] for b in bbs[:-1]]
    k = build8.STAND_H * 2 / float(np.median(hs))
    # 头部中心 x：各帧头顶 22% 的中心取中位数
    hx = []
    for al, b in zip(als, bbs):
        top = al[b[1]:b[1] + int((b[3] - b[1]) * 0.22)]; xs = np.nonzero(top.any(0))[0]; hx.append((xs.min() + xs.max()) / 2)
    hxm = float(np.median(hx))
    if mo_dir:
        # 高马尾偏向一侧，按停步时的双脚中心确定镜像原点。
        feet = als[-1][y1 - height // 10:y1]
        hxm = float(np.nonzero(feet)[1].mean())
    pad = 4
    cw = round((x1 - x0) * k) + pad * 2; ch = round((y1 - y0) * k) + pad
    sh = Image.new('RGBA', (cw * len(ims), ch), (0, 0, 0, 0))
    for i, im in enumerate(ims):
        # 向落脚基线靠拢，保留三分之一的原始起伏。
        dy = round((y1 - bbs[i][3]) * 2 / 3) if stand_idx is not None else 0
        c = im.crop((x0, y0 - dy, x1, y1 - dy)).resize((round((x1 - x0) * k), round((y1 - y0) * k)), Image.LANCZOS)
        sh.alpha_composite(c, (i * cw + pad, ch - c.height))
    size = [cw / 2, ch / 2, round(((hxm - x0) * k + pad) / 2, 2), len(ims) - 1, FPS]
    if stand_idx is None:
        align_walk(sh, size, *(idle_info or idle_sheet(d)))
    edge = [i for i in range(len(ims)) if np.array(sh.crop((i * cw, 0, (i + 1) * cw, ch)).getchannel('A'))[:, [0, -1]].max() > 40]
    print(d, 'frames', len(ims) - 1, '+idle  scale', round(k, 4), 'size', size, 'sheet', sh.size, 'head-x spread', round(max(hx) - min(hx), 1), 'edge-touch', edge)
    return sh, size

def idle_sheet(name):
    # 8×8 待机图集。整段统一裁剪、缩放，保留呼吸起伏，脚底贴齐格底。
    with Image.open(f'{R}/export/dao-idle/{name}.webp') as src:
        assert src.n_frames == 64
        frames = []
        for i in range(src.n_frames):
            src.seek(i)
            frames.append(src.convert('RGBA'))
    boxes = [f.getchannel('A').point(lambda v: 255 if v > 40 else 0).getbbox() for f in frames]
    left, top = min(b[0] for b in boxes), min(b[1] for b in boxes)
    right, bottom = max(b[2] for b in boxes), max(b[3] for b in boxes)
    scale = build8.STAND_H * 2 / np.median([b[3] - b[1] for b in boxes])
    w, h = round((right - left) * scale), round((bottom - top) * scale)
    cw, ch = 208, 248
    assert w <= cw - 4 and h <= ch - 2
    x = (cw - w) // 2
    sheet = Image.new('RGBA', (cw * 8, ch * 8))
    for i, frame in enumerate(frames):
        cell = frame.crop((left, top, right, bottom)).resize((w, h), Image.LANCZOS)
        sheet.paste(cell, (i % 8 * cw + x, i // 8 * ch + ch - h))
    # 以固定的双脚中心为原点，减少停步时的横向跳动。
    feet = np.asarray(frames[0].getchannel('A'))[bottom - 25:bottom]
    pivot = x + (np.nonzero(feet > 128)[1].mean() - left) * scale
    return sheet, [cw // 2, ch // 2, round(float(pivot) / 2, 2), 64, 20, 8]

def preview(sh, size, name):
    cw, ch = int(size[0] * 2), int(size[1] * 2); n = size[3]; gif = []
    for i in range(n):
        f = Image.new('RGBA', (cw, ch), (96, 110, 96, 255)); f.alpha_composite(sh.crop((i * cw, 0, (i + 1) * cw, ch)))
        gif.append(f.convert('RGB').resize((cw // 2, ch // 2), Image.LANCZOS))
    gif[0].save(f'{OUT}/{name}.gif', save_all=True, append_images=gif[1:], duration=round(1000 / FPS), loop=0)

def main(install):
    res = {}
    for dr, (d, idx) in CYCLE.items():
        sh, size = sheet(d, idx); name = f'walk_{dr}_dao'
        sh.save(f'{OUT}/{name}.webp', quality=92, method=6); preview(sh, size, name); res[dr] = (sh, size)
    json.dump({k: v[1] for k, v in res.items()}, open(f'{OUT}/size.json', 'w'), indent=1)
    if not install: return
    js = open(R + '/js/assets.js', 'rb').read()
    for dr, (sh, size) in res.items():
        for k in KEYS:
            n = f'walk_{dr}_{k}'
            sh.save(f'{R}/assets/{n}.webp', quality=92, method=6)
            new = (f'"{n}": ' + json.dumps(size)).encode()
            js, c = re.subn(rb'"' + n.encode() + rb'": \[[^\]]*\]', new, js)
            assert c == 1, (n, c)
    open(R + '/js/assets.js', 'wb').write(js)
    # 资源清单里同步文件字节数
    mp = R + '/data/assets_manifest.json'; man = json.load(open(mp, encoding='utf-8'))
    for dr in res:
        for k in KEYS:
            n = f'walk_{dr}_{k}'; man[n]['bytes'] = os.path.getsize(f'{R}/assets/{n}.webp')
    json.dump(man, open(mp, 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
    print('installed', [f'walk_{d}_{k}' for d in res for k in KEYS])

if __name__ == '__main__':
    main('--install' in sys.argv)
