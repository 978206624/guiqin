#!/usr/bin/env python3
"""Bake alpha-only animation layers for Molong's Thunderstorm.
Requires Pillow, NumPy and SciPy. No target, scenery, shadow or UI is baked.
Run from any directory with the unmodified game textures checked out.
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter
import math
import numpy as np

ART = Path(__file__).resolve().parents[1] / 'unity/Assets/Resources/GuiQin/Art'
W,H=510,470
S=1.16
LZ=Image.Resampling.LANCZOS
clamp=lambda v:max(0.,min(1.,v))
lerp=lambda a,b,t:a+(b-a)*t
il=lambda a,b,t:clamp((t-a)/(b-a))
sm=lambda t:t*t*(3-2*t)
E=np.array([344.-180*S,410.-114*S])
B=E+np.array([-4.,-78*S*.53])
fire=1.82
impact=2.002
from scipy.sparse import lil_matrix
from scipy.sparse.linalg import spsolve
from scipy.ndimage import gaussian_filter, label, distance_transform_edt

# Original pose cuts at the same resolution and pivot as the preview renderer.
ATLAS=Image.open(ART / 'bp_ss_1221.png').convert('RGBA')
centers={
 0:[(160,39,11.8),(182.8,83.6,13.1),(160.0,119.1,13.2),(82.5,144.3,13.1),(63.4,101.7,12.2)],
 4:[(142.4,52.8,11.6),(172.8,92.9,12.6),(163.7,131.2,12.5),(91.5,150.2,13.0),(56.3,119.5,12.7)],
 5:[(157.5,38.0,12.0),(175.5,80.2,13.1),(148.5,125.0,13.3),(79.6,140.8,13.0),(53.4,107.5,12.9)],
 6:[(146.7,29.4,11.7),(168.9,79.0,12.9),(161.9,126.3,13.4),(78.0,147.0,12.9),(50.5,102.8,12.5)],
 7:[(142.1,25.5,12.4),(181.2,79.5,12.1),(176.6,126.3,13.5),(86.0,151.8,12.6),(59.3,109.0,12.6)],
}
def original(idx):
    x,y=idx%6*594,idx//6*452
    return ATLAS.crop((x,y,x+594,y+452)).resize((264,200),Image.Resampling.LANCZOS)

# Small 4-channel biharmonic fill. Mask is limited to the original pearl/rim
# pixels. Untouched pixels (including exposed claws, horns, and belly) stay
# bit-identical; buried material is reconstructed for these preview frames.
K={(0,0):20,(1,0):-8,(-1,0):-8,(0,1):-8,(0,-1):-8,(-1,1):2,(1,-1):2,(-1,-1):2,(1,1):2,
    (2,0):1,(-2,0):1,(0,2):1,(0,-2):1}
def unpremult(v):
    s=v.copy()
    s[...,:3]=np.divide(s[...,:3],s[...,3,None],out=np.zeros_like(s[...,:3]),where=s[...,3,None]>.002)
    return Image.fromarray(np.uint8(np.round(np.clip(s,0,1)*255)),'RGBA')
def inpaint(img,cx,cy,r,slot):
    yy,xx=np.mgrid[:img.shape[0],:img.shape[1]];dist=np.hypot(xx-cx,yy-cy)
    m=dist<r
    keys=np.column_stack(np.nonzero(m))
    idx={tuple(t):n for n,t in enumerate(keys)}
    a=lil_matrix((len(keys),len(keys)),dtype=np.float64); b=np.zeros((len(keys),4))
    for i,(y,x) in enumerate(keys):
        for (dy,dx),k in K.items():
            q=(y+dy,x+dx)
            if q in idx:a[i,idx[q]]=k
            else:b[i,:]-=k*img[q]
    out=img.copy()
    v=np.clip(spsolve(a.tocsr(),b),0,1);v[:,:3]=np.minimum(v[:,:3],v[:,3,None])
    # Restore texture density on the covered portions of belly/side, but never
    # synthesize texture across a boundary or touch any uncovered scale.
    if slot in (2,3):
        bz=img[:,:,:3]-gaussian_filter(img[:,:,:3],sigma=(1.3,1.3,0))
        # Borrow fine texture from the clear belly patch, not from a light orb.
        tx=np.clip(104+((keys[:,1]-round(cx)+13)%23),0,263)
        ty=np.clip(104+((keys[:,0]-round(cy)+17)%26),0,199)
        w=np.clip((r-dist[m])*.3,0,1)*np.clip((v[:,3]-.78)*4,0,1)
        v[:,:3]=np.maximum(0,np.minimum(v[:,3,None],(v[:,:3]+.58*bz[ty,tx]*w[:,None])))
    # Snap remaining subpixel haze towards transparent inside the removed
    # sphere, preserving all unmasked pixels.
    ga=np.clip((v[:,3]-.105)/.895,0,1)
    v[:,:3]*=np.divide(ga,v[:,3],out=np.zeros_like(ga),where=v[:,3]>0)[:,None]
    v[:,3]=ga
    out[m]=v
    return out
def sphere(src,cx,cy,r):
    # Extract the actual painted pearl and lens rim, excluding neighboring
    # pixels that don't belong to the circular aura.
    pad=2
    c=np.asarray(src.crop((round(cx-r-pad),round(cy-r-pad),round(cx+r+pad+1),round(cy+r+pad+1)))).copy()
    yy,xx=np.mgrid[:c.shape[0],:c.shape[1]]
    d=np.hypot(xx-(cx-round(cx-r-pad)),yy-(cy-round(cy-r-pad)))
    a=np.clip((r-1-d)/2.3,0,1)
    c[...,3]=np.uint8(np.round(c[...,3]*a))
    return Image.fromarray(c,'RGBA')
plate={};orbs={}
for i,cc in centers.items():
    src=original(i)
    p=np.asarray(src).astype(np.float64)/255
    p[...,:3]*=p[...,3,None]
    orbs[i]=[sphere(src,*q) for q in cc]
    for j,(cx,cy,r) in enumerate(cc):
        solid,_=label(p[...,3]>.24)
        n=solid[round(cy),round(cx)]
        core=(solid==n)
        if n and 170<core.sum()<800:
            ay,ax=np.mgrid[:200,:264]
            dc=distance_transform_edt(~core)
            dd=distance_transform_edt(~((solid>0)&~core))
            take=(dc<dd)&(dc<3.4)&(np.hypot(ax-cx,ay-cy)<r+4.25)
            p[take]=0
        else:
            p=inpaint(p,cx,cy,r+4.0,j)
    plate[i]=unpremult(p)

source=Image.open(ART / 'pfx_ss_1221.png').convert('RGBA')
fw=source.width//4
assert fw==221 and source.height==166
pfx=[source.crop((i*fw,0,(i+1)*fw,source.height)) for i in range(4)]
def soft_add(dst, rgb, mask):
    dst += np.power(np.array(rgb,dtype=np.float32).reshape(1,1,3)/255.,2.2) * np.asarray(mask,dtype=np.float32)[...,None]

def jagged(anchors, amp, seed, rounds):
    pts=[np.array(q,dtype=float) for q in anchors]
    rng=np.random.default_rng(seed)
    for k in range(rounds):
        out=[]
        for a,b in zip(pts,pts[1:]):
            d=b-a; mag=math.hypot(*d)
            perp=np.array([-d[1],d[0]])/max(1,mag)
            mid=a+d*rng.uniform(.34,.64)+perp*rng.uniform(-1,1)*min(mag*.35,amp*.47**k)
            out.extend([a,mid])
        pts=out+[pts[-1]]
    return np.stack(pts)
def cut(points, progress):
    d=np.linalg.norm(np.diff(points,axis=0),axis=1)
    maxd=d.sum()*clamp(progress)
    seg=np.cumsum(d)
    ii=np.searchsorted(seg,maxd,side='right')
    if ii>=len(d):return points
    before=seg[ii-1] if ii else 0.
    tip=points[ii]+(points[ii+1]-points[ii])*((maxd-before)/max(.001,d[ii]))
    return np.concatenate([points[:ii+1],tip[None,:]],axis=0)
GZ=3
def mask_new():return Image.new('L',(W*GZ,H*GZ))
def mark(mask, points, width, value, distal=1.):
    if len(points)<2 or value<.003:return
    d=ImageDraw.Draw(mask)
    for i,(a,b) in enumerate(zip(points,points[1:])):
        p=i/max(1,len(points)-2)
        w=round(GZ*width*lerp(1.,distal,p))
        vv=round(255*value*lerp(1.,.64 if distal<.72 else .9,p))
        d.line((*tuple(a*GZ),*tuple(b*GZ)),fill=max(0,min(255,vv)),width=max(1,w))
        if w>2:d.ellipse((*(b*GZ-w/2),*(b*GZ+w/2)),fill=max(0,min(255,vv)))
def trunk_mark(mask,points,width,value):
    # Warm central channel with irregular width: brightest through its belly,
    # then tapers at the bottom. Render on an oversampled subpixel mask.
    if len(points)<2 or value<.003:return
    d=ImageDraw.Draw(mask)
    for i,(a,b) in enumerate(zip(points,points[1:])):
        frac=(a[1]-74.)/(ty-74.)
        taper=.47+.55*math.sin(math.pi*clamp(frac))**.63
        if frac>.78:taper=max(.39,1.-il(.78,1.,frac)*.50)
        taper*=.97+.07*math.sin(i*2.15)
        w=max(1,round(width*taper*GZ))
        vv=round(255*value*lerp(.94,1.,frac))
        aa=a*GZ;bb=b*GZ
        d.line((*aa,*bb),fill=max(0,min(255,vv)),width=w)
        if w>2:
            d.ellipse((*(bb-w/2),*(bb+w/2)),fill=max(0,min(255,vv)))
def to_mask(x,blur=0):
    y=x.resize((W,H),LZ)
    return np.asarray(y.filter(ImageFilter.GaussianBlur(blur)) if blur else y).astype(np.float32)/255

# Art-direct the macro strike, then subdivide to uneven electrical forks.
tx,ty=B
DMAIN=jagged([(tx+37,74),(tx+24,91),(tx+21,102),(tx+6,117),
    (tx+9,128),(tx-3,143),(tx-7,163),(tx-2,ty-12),(tx,ty)],5.4,295,2)
BRANCHES=[]
for seed, where, d,v, kick in [
    (21,.16,-36,4,-14),(37,.29,50,24,35),(66,.52,-57,29,-51),
    (70,.61,33,33,30),(113,.74,-34,32,-41),(37,.82,21,24,14)
]:
    p=DMAIN[round(where*(len(DMAIN)-1))]
    dx,dy=float(d),float(v)
    b=jagged([p,p+np.array([dx*.52,dy*.36-4]),
                    p+np.array([dx*.75,dy*.67+2]),p+np.array([dx,dy])],3.6,seed,2)
    BRANCHES.append((where,b,.78))
    q=b[len(b)//2]
    br=jagged([q,q+np.array([kick*.29,6.5]),q+np.array([kick*.53,16.3])],1.9,seed+12,1)
    BRANCHES.append((where+.09,br,.38))
origin_step=impact-.055
ground_y,ground_x=np.mgrid[:H,:W]
swarm=np.random.default_rng(58)
embers=[(swarm.uniform(-math.pi+.12,-.13),swarm.uniform(20,69),swarm.uniform(.01,.20),swarm.uniform(.4,1.0)) for _ in range(34)]
def electric_head(cell,box,cy,cx,rx,ry):
    im=cell.crop(box).convert('RGBA')
    v=np.asarray(im).copy()
    yy,xx=np.mgrid[:im.height,:im.width]
    edge=np.sqrt(((xx-cx)/rx)**2+((yy-cy)/ry)**2)
    alpha=np.clip((1-edge)*3.8,0,1)
    v[...,3]=np.uint8(np.round(v[...,3]*alpha))
    return Image.fromarray(v,'RGBA')
ELECTRIC=[
    electric_head(pfx[2],(24,16,124,141),62,52,52,63),
    electric_head(pfx[3],(132,11,221,148),67,49,47,70),
]
def side_build():
    out=[]
    for j,(xoff,yoff,high,delay) in enumerate([(-32,3,61,.137),(37,-1,69,.415),(-23,-10,54,.709),(25,5,47,1.049)]):
        x=E[0]+xoff; y=E[1]+yoff; y0=y-high
        path=jagged([(x-8*(-1)**j,y0),(x+5*(-1)**j,y0+high*.28),
            (x-4*(-1)**j,y0+high*.56),(x,y)],3.4,707+j,2)
        at=path[len(path)//2]
        branch=jagged([at,at+np.array([14*(-1)**j,7]),at+np.array([18*(-1)**j,18])],2.2,911+j,1)
        out.append((delay,path,branch,np.array([x,y])))
    return out
STORM_SIDES=side_build()
def side_storm(im,t):
    dt=t-impact
    for j,(delay,path,branch,ground) in enumerate(STORM_SIDES):
        age=dt-delay
        if not 0<=age<.143:continue
        descent=il(0,.041,age)
        strength=(lerp(.27,.78,descent) if descent<1 else lerp(.78,0,sm(il(.046,.143,age)))) * (1.-j*.16)
        hot=mask_new();soft=mask_new()
        a=cut(path,descent)
        mark(soft,a,3.7,.64*strength,.4)
        mark(hot,a,1.22,.95*strength,.55)
        br=cut(branch,il(.32,1,descent))
        mark(soft,br,1.6,.64*strength,.3)
        mark(hot,br,.53,.75*strength,.28)
        soft_add(im,(129,106,255),to_mask(soft,2.9)*1.35)
        soft_add(im,(236,233,255),to_mask(hot)*.99)
        if age>=.04:
            g=np.exp(-(((ground_x-ground[0])/12)**2+((ground_y-ground[1])/3.2)**2))
            soft_add(im,(150,138,255),g*strength*.27)

GROUND_TENDRILS=[
    jagged([E+[-1,0],E+[-14,-6],E+[-27,-4],E+[-45,2]],1.7,71,2),
    jagged([E+[3,-1],E+[14,4],E+[31,-1],E+[44,7]],1.9,50,2),
    jagged([E+[0,1],E+[-12,8],E+[-25,3],E+[-40,12]],1.2,99,2),
    jagged([E+[5,-2],E+[17,-8],E+[22,-13],E+[39,-11]],1.4,61,2),
]
def ground_residue(im,t):
    dt=t-impact
    if not .09<=dt<1.30:return
    ramp=sm(il(.09,.18,dt))
    # Flow along the stage plane; by the end only slim traces near the feet
    # remain. Smooth slowly varying intensity avoids camera-wide flashing.
    env=lerp(.78,.42,il(.19,1.10,dt))*(1-sm(il(1.20,1.30,dt)))
    active_beats=sum(math.exp(-((dt-x)/.122)**2) for x in (.18,.46,.75,1.093))
    v=ramp*env
    band=np.exp(-(((ground_x-E[0]+4)/43)**2+((ground_y-E[1]-2)/10.4)**2))
    soft_add(im,(106,108,241),band*v*(.045+.045*min(1,active_beats)))
    haze=mask_new();core=mask_new()
    for j,lon in enumerate(GROUND_TENDRILS):
        f=((dt-.09)*1.67+j*.26)%1.
        n=1.-.44*il(.71,1.30,dt)
        lo=max(0,f*.70-.04)
        hi=min(1,lo+.29+.25*n)
        chunk=cut(lon,hi)
        trim=min(len(chunk)-2,int(len(chunk)*(.47*lo)))
        chunk=chunk[trim:]
        glow=(.43+.57*math.sin(math.pi*f)**2)*v*(.58+.42*min(1,active_beats))
        mark(haze,chunk,2.6,glow,.53)
        mark(core,chunk,1.06,glow*.66,.33)
    soft_add(im,(115,106,242),to_mask(haze,.95)*.90)
    soft_add(im,(224,216,255),to_mask(core)*.67)
def strike(im, at, at_feet, t):
    aged=t-impact
    if t<origin_step or aged>.285:return
    p=il(origin_step,impact,t)
    if aged<.105:
        strength=lerp(.13,.73,sm(p)) if aged<0 else lerp(1,.11,sm(il(.030,.105,aged)))
        trunk=cut(DMAIN,p**.81)
        lumo=mask_new(); sp=mask_new(); hot=mask_new()
        trunk_mark(lumo,trunk,6.8,.66*strength)
        trunk_mark(sp,trunk,4.6,.93*strength)
        trunk_mark(hot,trunk,3.42,.99*strength)
        for when,branch,w in BRANCHES:
            n=il(when,min(.999,when+.37),p)
            if n<.02:continue
            tail=cut(branch,n)
            mark(lumo,tail,w*2.6,.51*strength,.16)
            mark(sp,tail,w*1.10,.80*strength,.24)
            mark(hot,tail,w*.71,.54*strength,.21)
        pool=to_mask(lumo,8.5)
        glow=to_mask(lumo,3.25)
        thin=to_mask(sp,.47)
        soft_add(im,(149,93,230),3.9*pool+1.34*glow+.56*thin)
        soft_add(im,(183,191,255),.47*glow+.83*thin)
        soft_add(im,(255,249,238),to_mask(hot)*1.19)
        if .05<p<1:
            px,py=trunk[-1]
            find=np.exp(-((ground_x-px)**2+(ground_y-py)**2)/48)
            soft_add(im,(223,193,255),find*.30*p)
    if 0<=aged<.285:
        p=il(0,.285,aged)
        light=math.exp(-aged*21)
        g=np.exp(-((ground_x-at_feet[0])/37)**2-((ground_y-at_feet[1])/7.4)**2)
        glow=np.exp(-((ground_x-at[0])/20)**2-((ground_y-at[1])/25)**2)
        contact=np.exp(-((ground_x-at_feet[0]-3)/15)**2-((ground_y-at_feet[1])/2.2)**2)
        soft_add(im,(130,99,232),g*(.25*light)+glow*(.095*light))
        soft_add(im,(248,237,255),contact*.57*light)
        if aged<.12:
            flash=np.exp(-((ground_x-at_feet[0]-2)/(16+92*aged))**2-((ground_y-at_feet[1]+1)/(3.3+25*aged))**2)
            soft_add(im,(212,166,255),flash*(.47*math.exp(-aged*24)))
            kick=mask_new(); pin=mask_new()
            for j in range(12):
                sign=(-1)**j
                v=19+9*(j%6)
                t0=.002+.004*(j%3)
                q=il(t0,.11+.013*(j%4),aged)
                if aged<t0 or q>=1:continue
                off=sign*v*(.15+.92*q)
                y=-5.0-8*math.sin(math.pi*q)*((j%4+1)/4)+1.8*(j%3)
                pt=at_feet+np.array([off,y])
                end=pt-np.array([sign*(5.3-4*q),-1.1*(1-q)])
                mark(kick,np.stack([end,pt]),2.25,.53*(1-q),.25)
                mark(pin,np.stack([end,pt]),1.1,.82*(1-q),.46)
            soft_add(im,(171,115,252),to_mask(kick,1.05))
            soft_add(im,(255,241,244),to_mask(pin)*.86)
        # Fine jagged tendrils crawl across the feet. Unlike the older stock
        # hit ring, they extend irregularly along the ground plane.
        tend=mask_new(); fine=mask_new()
        for j,(angle,radius,life,strength) in enumerate(embers):
            if aged>life+.04:continue
            q=clamp(aged/(life+.04)); fade=(1-q)**1.45
            d=np.array([math.cos(angle),math.sin(angle)*.24])
            z=at_feet+d*radius*(.11+.8*q)
            if j<8:
                d0=np.array([d[0],d[1]])
                drift=(1.5+j%3)*math.sin(1.2+j)
                path=np.stack([at_feet+d0*radius*k for k in [.03,.14+.14*q,.21+.29*q,.30+.55*q]])
                path[1,1]+=drift
                path[2,1]-=drift*.5
                mark(tend,path,1.2,.34*fade,.26)
                mark(fine,path,.59,.28*fade,.25)
            else:
                z[1]-=5*math.sin(math.pi*q)*strength
                ex=z-d*lerp(2.5,5.5,strength)*(1-q)
                mark(tend,np.stack([ex,z]),1.3,.68*fade*strength,.29)
                mark(fine,np.stack([ex,z]),.65,.76*fade*strength,.4)
        soft_add(im,(147,126,227),to_mask(tend,.78)*1.11)
        soft_add(im,(243,226,255),to_mask(fine)*.79)


def save_art():
    # Standard Unity battle pose geometry, plus any transparent gap.
    body=Image.new('RGBA',(5*264,200))
    for i,n in enumerate((0,4,5,6,7)):body.paste(plate[n],(i*264,0))
    body.save(ART / 'molong_qk_body.png',optimize=True)

    # 25 original pearls (five per pose), merged pearl, and two original sfx crops.
    tiles=Image.new('RGBA',(7*78,4*78))
    arts=[im.resize((37,37),LZ) for pose in (0,4,5,6,7) for im in orbs[pose]]
    front=Image.open(ART / 'pd_ss_1221.png').convert('RGBA')
    arts.append(front.crop((253,104,306,156)).resize((53,52),LZ))
    arts.extend(im.resize((65,59),LZ) for im in ELECTRIC)
    for i,im in enumerate(arts):
        tiles.paste(im,(i%7*78+(78-im.width)//2,i//7*78+(78-im.height)//2))
    tiles.save(ART / 'molong_qk_parts.png',optimize=True)

    # 55 samples from the descending leader to the last residual floor sparks.
    # Reference render at S=1.16; ground pivot avoids sliding under moving targets.
    frame_count=55
    atlas=Image.new('RGB',(8*206,7*244))
    for i in range(frame_count):
        t=origin_step+i/40.
        layer=np.zeros((H,W,3),dtype=np.float32)
        strike(layer,B,np.array(E),t)
        ground_residue(layer,t)
        side_storm(layer,t)
        out=np.uint8(np.round(np.power(np.clip(layer,0,1),1/2.2)*255))
        crop=Image.fromarray(out,'RGB').crop((30,66,234,308))
        atlas.paste(crop,(i%8*206+1,i//8*244+1))
    atlas.save(ART / 'molong_qk_storm.png',optimize=True)

if __name__=='__main__':save_art()
