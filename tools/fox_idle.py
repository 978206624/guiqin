"""Bake the 64-frame Unity fox idle from the original battle sheet. Python + Pillow, numpy, scipy.
Run from repo root; optional argument: output preview.gif. Does not modify attack frames.
"""
import math
from pathlib import Path
import sys

import numpy as np
from PIL import Image
from scipy.ndimage import map_coordinates

base = Path(__file__).resolve().parents[1] / "unity/Assets/Resources/GuiQin"
sheet = Image.open(base / "Art/bp_ss_bs20.png").convert("RGBA")
assert sheet.size == (3834, 690)
# Trim transparent sides symmetrically about the original pivot. Leave gutters.
source = np.array(sheet.crop((0, 0, 639, 345)), dtype=np.float32)
source[:, :, :3] *= source[:, :, 3:] / 255
y, x = np.mgrid[0:345, 111:527].astype(np.float32)
X, Y = x * (700/639), y * (380/345)


def soft(v):
    t = np.clip(v, 0, 1)
    return t*t*(3-2*t)


def spot(cx, cy, w, h):
    return np.exp(-((X-cx)/w)**2-((Y-cy)/h)**2)


# Pin the feet, leg bracelets and tail roots; shape the motion along each tuft.
feet = soft((305-Y)/90)
head = soft((320-X)/55)*soft((240-Y)/100)
chest = spot(221, 185, 48, 67)
neck = spot(294, 145, 95, 96)
silk = spot(350, 91, 57, 73) + .6*spot(365, 155, 44, 35)
tip = spot(295, 207, 38, 10)
tail = soft((X-336)/74)*soft((333-Y)/38)
tufts = [(440,50,76,90, 9,5), (539,120,47,59, 4,8),
         (540,202,68,37, 5,8), (529,264,69,34, 4,6),
         (472,283,60,37, 4,6), (409,310,50,32, 4,3)]
weights = [(spot(*p[:4])*tail, *p[4:]) for p in tufts]
fires = [(204,312), (320,351), (440,345)]


def frame(t):
    # Inverse deformation field. Each motion uses integer multiples of a loop.
    breath = math.sin(t)
    dx = feet*(head*.85*breath + chest*1.7*breath + silk*3.6*math.sin(t-.55))
    dy = feet*(head*3*breath + neck*2*breath + chest*1.8*breath
               + silk*4*math.sin(t-.85) + tip*3*math.sin(2*t-.55))
    for i,(mask, ax, ay) in enumerate(weights):
        a = t - i*1.07 - (X-400)*.004
        dx += mask*ax*(np.sin(a) + .2*np.sin(2*a))
        dy += mask*ay*(np.cos(a+.45) + .17*np.sin(2*a))
    # Add only light, never motion, around the planted paws.
    glow = np.zeros_like(x)
    for i,(fx,fy) in enumerate(fires):
        a = t*3 + i*2.1
        glow += spot(fx,fy,23,12)*(.25+.15*math.sin(a))
        for j in range(3):
            u = (2*t/(2*math.pi)+j/3+i*.23) % 1
            glow += spot(fx-18+16*j+4*math.sin(a+j),fy-6-35*u,1.75,3)*math.sin(math.pi*u)**2
    xy = [y+dy, x+dx]
    rgba = np.stack([map_coordinates(c, xy, order=1, mode="nearest")
                     for c in source.transpose(2,0,1)], axis=-1)
    alpha = rgba[:,:,3:] / 255
    light = np.clip(glow[:,:,None],0,1)
    alpha += (1-alpha)*light
    rgba[:,:,:3] += light*[255,164,52]
    rgba[:,:,:3] /= np.maximum(alpha,1/255)
    rgba[:,:,3:] = alpha*255
    return Image.fromarray(np.clip(rgba,0,255).astype(np.uint8)).resize((240,199),Image.Resampling.LANCZOS)


atlas = Image.new("RGBA",(8*248,8*204))
for i in range(64):
    atlas.paste(frame(2*math.pi*i/64), ((i%8)*248+4,(i//8)*204+2))
out = base / "Art/idle_bs20.png"
out.parent.mkdir(exist_ok=True)
atlas.save(out)
if len(sys.argv) > 1:
    # Decode the exact atlas, with a static dark backdrop only for the GIF.
    atlas = Image.open(out)
    frames = []
    for i in range(64):
        u,v = (i%8)*248+4,(i//8)*204+2
        sprite = atlas.crop((u,v,u+240,v+199))
        canvas = Image.new("RGBA",(288,236),(24,27,43,255))
        canvas.alpha_composite(sprite,(24,18))
        frames.append(canvas.convert("RGB").resize((432,354),Image.Resampling.LANCZOS))
    palette = frames[0].quantize(256)
    frames = [f.quantize(palette=palette,dither=Image.Dither.NONE) for f in frames]
    frames[0].save(sys.argv[1],save_all=True,append_images=frames[1:],loop=0,duration=50,optimize=False)
