"""Bake Qinglong's battle idle from its committed first battle pose (Pillow/NumPy/SciPy).

Run from anywhere; optional --preview PATH exports the actual atlas frames as a GIF.
The battle sheet, including the original idle and attack frames, is never written.
"""
import argparse
from io import BytesIO
import math
from pathlib import Path
import subprocess

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import map_coordinates

ROOT = Path(__file__).resolve().parents[1]
ART = Path("unity/Assets/Resources/GuiQin/Art")
SRC = ART / "bp_ss_1227.png"
OUT = ART / "idle_ss_1227.png"
N, COLS, STEP_MS = 48, 8, 70
FW, FH, CW, CH, G = 240, 290, 248, 298, 4
X0, Y0, W, H = 69, -16, 384, 464
TAU = 2 * math.pi
LZ = Image.Resampling.LANCZOS


def smooth(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


Y, X = np.mgrid[Y0:Y0+H, X0:X0+W].astype(np.float32)


def spot(cx, cy, wx, wy):
    return np.exp(-((X-cx)/wx)**2-((Y-cy)/wy)**2)


def window(x0, x1, y0, y1, feather):
    return (smooth((X-x0)/feather) * smooth((x1-X)/feather)
            * smooth((Y-y0)/feather) * smooth((y1-Y)/feather))


# Hard pin at the hem/boots; face moves only with the small torso breath.
pin = smooth((395-Y)/86)
breath_zone = spot(242, 204, 112, 133) * (1-window(300, 450, -26, 177, 16))
mane = window(237, 367, 150, 283, 22) * smooth((X-240)/64)
horn_tips = window(177, 304, -12, 124, 16) * smooth((114-Y)/85)
ribbon_left = spot(151, 308, 36, 43) * smooth((193-X)/31)
ribbon_right = spot(394, 305, 39, 44) * smooth((X-356)/30)
ribbon_upper = spot(369, 224, 34, 30) * smooth((X-340)/40)
cords = (spot(192, 351, 15, 25) * smooth((Y-320)/40)
         + spot(351, 342, 20, 24) * smooth((Y-308)/40))
spirit = window(300, 451, -26, 175, 16)
spirit_tail = spot(405, 125, 24, 24) * spirit


def load_pose():
    if (ROOT / SRC).is_file():
        sheet = Image.open(ROOT / SRC)
    else:
        # The cloud checkout skips the large stock art; use the identical Git blob.
        sheet = Image.open(BytesIO(subprocess.check_output(
            ["git", "show", f"HEAD:{SRC.as_posix()}"], cwd=ROOT)))
    if sheet.size != (3132, 896):
        raise ValueError(f"Unexpected battle sheet size: {sheet.size}")
    pose = np.asarray(sheet.crop((0, 0, 522, 448)).convert("RGBA"), dtype=np.float32).copy()
    pose[:, :, :3] *= pose[:, :, 3:] / 255
    return pose


def render(pose, t):
    breath = math.sin(t)
    # Coordinate field: grounded body, tiny torso rise, overlapping mane and silk.
    dx = pin * (1.5*breath_zone*breath + 4.6*mane*np.sin(t-.7-(X-272)*.018)
                + 2.3*horn_tips*math.sin(t-.4) + 7.5*ribbon_left*np.sin(t-(Y-282)*.027)
                - 7.5*ribbon_right*np.sin(t-.9-(Y-270)*.025)
                + 3.2*ribbon_upper*math.sin(t+.5) + 4.4*cords*math.sin(t-1.4))
    dy = pin * (2.8*breath_zone*breath + 3.4*mane*np.cos(t-.7-(X-272)*.018)
                + 1.0*horn_tips*math.sin(t-.4) + 4.9*ribbon_left*math.sin(t-1.15)
                + 4.2*ribbon_right*math.sin(t-1.9) + 3.4*ribbon_upper*math.sin(t-.3)
                + 1.8*cords*math.sin(t-.9))
    angle = .050 * math.sin(t-.8)
    dx += spirit*(5.1*math.sin(t+.4)-(Y-92)*angle) + 3.0*spirit_tail*math.sin(2*t-.4)
    dy += spirit*(5.7*math.cos(t+.5)+(X-368)*angle) + 3.3*spirit_tail*math.sin(2*t-1.3)
    coords = (Y+dy, X+dx)
    pix = np.stack([map_coordinates(c, coords, order=1, mode="constant",
                                    cval=0, prefilter=False)
                    for c in pose.transpose(2, 0, 1)], axis=-1)
    alpha = pix[..., 3:] / 255
    pix[..., :3] /= np.maximum(alpha, 1/255)
    child = Image.fromarray(np.uint8(np.clip(pix, 0, 255)))

    # Small, softly fading motes follow the *existing* dragon spirit; no attack flash.
    light = np.zeros_like(X)
    for j in range(5):
        u = (t/TAU + j/5) % 1
        px = 426 - 33*u + 8*math.sin(t + j*1.7)
        py = 154 - 35*u + 5*math.cos(t+j)
        light += (math.sin(math.pi*u)**2
                  * (.23*spot(px,py,3.7,3.9) + .39*spot(px,py,1.25,1.5)))
    light = np.clip(light, 0, .76)
    mist = np.empty_like(pix, dtype=np.uint8)
    mist[..., :3] = (143, 231, 217)
    mist[..., 3] = np.uint8(light*255)
    return Image.alpha_composite(Image.fromarray(mist), child).resize((FW, FH), LZ)


def cell(atlas, i):
    x, y = i % COLS * CW + G, i // COLS * CH + G
    return atlas.crop((x, y, x+FW, y+FH))


def make_preview(atlas, dest):
    w, h = 382, 374
    y,x = np.mgrid[:h,:w]
    bg = np.empty((h,w,3), dtype=np.uint8)
    vignette = np.exp(-((x-189)/189)**2-((y-184)/165)**2)
    shadow = np.exp(-((x-191)/37)**2-((y-331)/5.0)**2)
    grain = ((x*13+y*7)%13)/13
    for ch,(lo, hi) in enumerate(zip((15,29,39),(20,32,32))):
        bg[:,:,ch] = lo + hi*vignette - 12*shadow + grain
    stage = Image.fromarray(bg).convert("RGBA")
    draw = ImageDraw.Draw(stage)
    draw.line((22, 344, 360, 344), fill=(57,90,90,255))
    font = ImageFont.load_default()
    draw.text((22, 352), "GUI QIN   /   QINGLONG", font=font, fill=(156,199,190,255))
    draw.text((278, 352), "BATTLE IDLE", font=font, fill=(130,171,163,255))
    frames = []
    for i in range(N):
        frame = stage.copy()
        frame.alpha_composite(cell(atlas,i).resize((264,319), LZ), (59, 14))
        frames.append(frame.convert("RGB"))
    sample = Image.new("RGB", (w*4,h*2))
    for j in range(8):
        sample.paste(frames[j*6], (j%4*w,j//4*h))
    p = sample.quantize(colors=256, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
    frames = [f.quantize(palette=p, dither=Image.Dither.NONE) for f in frames]
    frames[0].save(dest, save_all=True, append_images=frames[1:], duration=STEP_MS,
                   loop=0, optimize=False)


def main():
    cli = argparse.ArgumentParser()
    cli.add_argument("--preview", type=Path)
    args = cli.parse_args()
    pose = load_pose()
    atlas = Image.new("RGBA", (COLS*CW, N//COLS*CH))
    for k in range(N):
        atlas.paste(render(pose, TAU*k/N), (k % COLS*CW+G, k // COLS*CH+G))
    atlas.save(ROOT / OUT, optimize=True)
    if args.preview:
        make_preview(atlas, args.preview)


if __name__ == "__main__":
    main()
