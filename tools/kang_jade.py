"""Bake Kanglong transparent layers using Python, Pillow, scipy and numpy.
Run python tools/kang_jade.py in a checkout containing the three Unity PNGs.
Cells 0:24 cast, 24:40 recovery, 40:58 fracture, 58:61 wave, 61 head.
"""
from pathlib import Path
import math
import numpy as np
from PIL import Image,ImageDraw,ImageFilter,ImageOps
from scipy.ndimage import label, binary_dilation
from scipy.interpolate import PchipInterpolator
root=Path(__file__).resolve().parents[1]/"unity/Assets/Resources/GuiQin/Art"
W,H=556,332
N=104; DELAY=40
IMPACT=2.00; HOLD=.08; RUN=N*DELAY/1000
LZ=Image.Resampling.LANCZOS
def load(f): return Image.open(root/f).convert('RGBA')
def split(im,dragon=False):
 a=np.array(im); labels,n=label(a[...,3]>70)
 idx=np.bincount(labels.ravel());idx[0]=0
 if dragon: idx[np.argmax(idx)]=0
 m=binary_dilation(labels==idx.argmax(),iterations=3)
 a[...,3]*=m
 return Image.fromarray(a)
sheet=load('bp_ss_1227.png')
stock=[ImageOps.mirror(split(sheet.crop((i%6*522,i//6*448,(i%6+1)*522,(i//6+1)*448)))) for i in range(8)]
pet=[im.resize((170,146),LZ) for im in stock]
front=load('pd_ss_1227.png')
spirit=split(front,dragon=True)
spirit=spirit.crop(spirit.getbbox())
pfx=load('pfx_ss_1227.png')
fw=pfx.width//7
wave=[]
for j in (4,5,6):
 z=pfx.crop((j*fw,0,(j+1)*fw,pfx.height))
 wave.append(z.crop(z.getbbox()))

X0,Y0=144,261
XT,YT=420,242
ZZ=(.20,.37,.57,.76,.94,1.13,1.34,1.52,1.68,1.75,1.82,1.92,2.00)
KX=(179,153,113,71,74,111,173,221,236,246,260,330,405)
KY=(149,164,157,124,94,79,77,93,98,99,111,151,195)
xp=PchipInterpolator(ZZ,KX); yp=PchipInterpolator(ZZ,KY)
clamp=lambda p:max(0.,min(1.,p))
def ss(p):
 q=clamp(p);return q*q*(3-2*q)
def trace(t):
 t=max(ZZ[0],min(ZZ[-1],t))
 return np.array((float(xp(t)),float(yp(t))))
def blank():return Image.new('RGBA',(W,H))
def rect(x,y,w,h):return (x-w/2,y-h/2,x+w/2,y+h/2)
def paste(dst,im,x,y,anchor=(.5,.5)):
 dst.alpha_composite(im,(round(x-im.width*anchor[0]),round(y-im.height*anchor[1])))
def colored(im,col,a):
 s=Image.new('RGBA',im.size,col);s.putalpha(im.getchannel('A').point(lambda v:round(v*clamp(a))));return s
def fade(im,a):
 if a>=.999:return im
 z=im.copy();z.putalpha(im.getchannel('A').point(lambda v:round(v*clamp(a))));return z
def blend(dst,new,blur=0):
 if blur:dst.alpha_composite(new.filter(ImageFilter.GaussianBlur(blur)))
 dst.alpha_composite(new)
def spray(o,t):
 age=t-IMPACT
 if not 0<=age<.72:return
 cx,cy=XT-18,YT-31
 layer=blank();d=ImageDraw.Draw(layer)
 def pt(x,y):return (float(x),float(y))
 # Sharp, asymmetric jade cleavage, not a circular radial splash.
 if age<.28:
  a=1-ss(age/.28)
  grow=.62+.38*ss(age/.10)
  l=70*grow
  blade=[(cx-l*.95,cy+l*.24),(cx-l*.10,cy-l*.03),(cx+l*.65,cy-l*.57),
         (cx+l*.26,cy-l*.055),(cx+l*1.06,cy-l*.11),(cx+l*.24,cy+l*.21),
         (cx-l*.33,cy+l*.22)]
  d.polygon(blade, fill=(70,171,138,round(230*a)))
  d.polygon([(cx-l*.76,cy+l*.20),(cx+l*.21,cy+l*.035),(cx+l*.70,cy-l*.27),
             (cx+l*.17,cy+l*.135),(cx-l*.29,cy+l*.245)],
             fill=(253,237,161,round(252*a)))
  d.line((cx-l*.54,cy+l*.14,cx+l*.14,cy+l*.08,cx+l*.49,cy-l*.16),
         fill=(255,251,211,round(247*a)),width=3)
  for coords in [[(-.25,.12),(.05,-.04),(.19,-.24),(.40,-.24),(.52,-.36)],
                 [(0,.11),(.18,.29),(.44,.31),(.63,.42)],
                 [(-.02,.01),(-.15,-.19),(-.13,-.32),(-.32,-.39)],
                 [(.19,-.23),(.17,-.44),(.29,-.62)]]:
   points=[pt(cx+l*x,cy+l*y) for x,y in coords]
   d.line(points,fill=(96,207,163,round(200*a)),width=3)
   d.line(points,fill=(237,233,163,round(220*a)),width=1)
 # Solid polygon fragments tumble outward from the collision with a clear direction.
 p=clamp(age/.72)
 for j in range(21):
  z=(j*17%31)/31
  skew=((j*11)%23)/23
  vx=(-38 if j%5==0 else 43)+96*z
  vy=-20-98*skew
  move=(1-(1-p)**1.6)
  xx=cx+vx*move
  yy=cy+vy*move+49*p*p
  ang=j*.801+(1.7+1.9*z)*p
  w=(2.4+6.6*z)*(1-p*.44)
  h=w*(.38+.27*skew)
  nx,ny=math.cos(ang),math.sin(ang)
  def local(u,v):return (xx+u*nx-v*ny,yy+u*ny+v*nx)
  a=round(249*(1-p)**1.64)
  col=(255,226,130,a) if j%3==0 else (105,214,160,a)
  d.polygon([local(-w,0),local(-w*.11,-h),local(w,h*.1),local(w*.25,h*.65)],fill=col)
  d.line([local(-w*.82,0),local(-w*.11,-h),local(w*.8,h*.10)],fill=(247,240,175,a),width=1)
 blend(o,layer,3.0)
def dragon(o,t,side=None):
 visible=1-ss((t-(IMPACT+.02))/.25)
 if visible<=0:return
 grow=ss((t-.43)/1.14)
 if t<.2:
  point=np.array([179.,149.+1.5*math.sin(t*16)])
 else:point=trace(t)
 if t>IMPACT:
  p=clamp((t-IMPACT)/.25)
  point=point+np.array((43*p,-13*p))
 sz=27+44*grow
 extent=(.18+.48*grow)
 tracks=[]
 for k in range(61):
  q=k/60
  tt=t-extent*q
  pt=trace(tt)
  if tt<.2:
   pt=trace(.2)+np.array((-10*q,5*q))
  if tt>IMPACT:
   p=clamp((tt-IMPACT)/.25)
   pt=pt+np.array((43*p,-13*p))
  tracks.append(pt)
 # Tail width tapers to the end; fins trace the same path rather than drifting with the head.
 if grow>.005 and side is None:
  shine=blank();s=ImageDraw.Draw(shine)
  core=blank();d=ImageDraw.Draw(core)
  for k in range(59,-1,-1):
   a,b=tracks[k],tracks[k+1];q=k/60
   r=(7+13*grow)*(1-q)**.75*grow
   opacity=visible*(1-q*.72)*min(1,2.3*grow)
   d.line((*a,*b),fill=(44,154,206,round(241*opacity)),width=max(1,int(r)))
   d.line((a[0],a[1]-r*.15,b[0],b[1]-r*.15),fill=(175,250,226,round(230*opacity)),width=max(1,int(r*.24)))
   s.line((*a,*b),fill=(40,204,243,round(210*opacity)),width=max(1,int(r*1.65)))
   if k%4==0 and r>2:
    drift=a-b;mag=max(.001,np.linalg.norm(drift));n=np.array((-drift[1],drift[0]))/mag
    s.line((*a,*(a+n*r)),fill=(79,205,206,round(146*opacity)),width=2)
    d.arc(rect(a[0],a[1]-r*.1,r*.6,r*.66),285,87,fill=(143,221,222,round(150*opacity)),width=1)
  o.alpha_composite(shine.filter(ImageFilter.GaussianBlur(8)))
  o.alpha_composite(core)
  sparks=blank();s=ImageDraw.Draw(sparks)
  for j in range(20):
   v=((t*1.45+j/20)%1);q=(j*19%43)/43
   idx=min(60,int(60*q))
   head=tracks[idx]
   x=head[0]+(v-.3)*(11+19*q)*math.sin(j*6.32)
   y=head[1]-v*(7+(j*9)%19)
   alpha=round(205*grow*visible*math.sin(v*math.pi)**2)
   s.ellipse(rect(x,y,2.2,2.2),fill=(145,255,212,alpha))
  o.alpha_composite(sparks)
 if side is not None:return
 z=spirit.resize((round(sz*.71),round(sz)),LZ)
 # Turn toward the target as the motion changes from orbit to dive.
 theta=0
 if .44<t<.96:z=ImageOps.mirror(z)
 elif 1.76<t:theta=-25*ss((t-1.76)/.20)
 if theta:z=z.rotate(theta,Image.Resampling.BICUBIC,expand=True)
 if grow>.01:
  h=blank()
  paste(h,colored(z,(81,231,244),.70*grow*visible),*point)
  o.alpha_composite(h.filter(ImageFilter.GaussianBlur(8)))
 paste(o,fade(z,visible),*point)
def loop_frame(play):
 # The impact frame holds for 80 ms, then the target moves sharply away.
 t=play if play<IMPACT else max(IMPACT,play-HOLD)
 age=t-IMPACT
 o=blank()
 p=ss((t-.18)/1.36)
 fall=ss((t-1.96)/.49)
 lift=42*p*(1-fall) + 2.5*math.sin(play/RUN*math.tau)
 x=X0+16*ss((t-1.63)/.52)*(1-fall)

 # Rising columns of flecks, a compressed water-seal beneath the caster.
 if .15<t<2.25:
  layer=blank();d=ImageDraw.Draw(layer)
  a=ss((t-.15)/.40)*(1-ss((t-1.86)/.39))
  for j in range(3):
   v=((t-.16)*.88+j/3)%1
   r=23+113*v
   d.ellipse(rect(X0,Y0-3,r,r*.23),outline=(118,230,217,round(198*math.sin(math.pi*v)*a)),width=2)
  for j in range(16):
   q=(j*.382)%1; v=(t*.85+q)%1
   px=X0+(j*29%81-40)*(.8+.2*v)
   py=Y0-95*v*math.sin(math.pi*.5*a)
   d.line((px,py,px+math.sin(j),py+3+7*v),fill=(142,244,213,round(142*a*math.sin(math.pi*v))),width=1)
  blend(o,layer,5)
 # The original sprites provide the caster's windup, release, and recovery poses.
 f=0 if t<.45 else 4 if t<.79 else 5 if t<1.75 else 6 if t<2.07 else 7 if t<2.50 else 0
 rot=(-3*math.sin(math.pi*p))*(1-fall)
 sprite=pet[f].rotate(rot,Image.Resampling.BICUBIC,expand=False) if abs(rot)>.25 else pet[f]
 if 0.8<t<1.36:
  paste(o,sprite,x,Y0-lift,(.5,1))
  dragon(o,t)
 else:
  if t<1.36:dragon(o,t)
  paste(o,sprite,x,Y0-lift,(.5,1))
 if 1.36<=t<1.75:dragon(o,t)
 # Brief charge point during the suspended beat; impact doesn't bleach the screen.
 if 1.47<t<1.74:
  l=blank();d=ImageDraw.Draw(l);v=clamp((t-1.47)/.27);a=math.sin(math.pi*v)
  px,py=trace(t)
  for rad in [10,22]:
   d.ellipse(rect(px+11,py-5,rad*v,rad*v*.63),outline=(255,225,150,round(218*a)),width=2)
  blend(o,l,4)
 return o
out=Image.new('RGBA',(2048,1984))
def put(i,img):
 out.paste(img,(i%8*256,i//8*248))
for i in range(40):
 t=i*1.74/23 if i<24 else 1.76+(i-24)*.048
 put(i,loop_frame(t+(HOLD if t>=2 else 0)).crop((34,37,290,285)))
for i in range(18):
 o=blank();spray(o,2+i*.04);put(40+i,o.crop((300,73,556,321)))
for i,im in enumerate(wave):
 a=Image.new('RGBA',(256,248));a.alpha_composite(im.resize((228,80),LZ),(14,84));put(58+i,a)
a=Image.new('RGBA',(256,248));a.alpha_composite(spirit.resize((50,71),LZ),(103,88));put(61,a)
out.save(root/'kang_jade.png',optimize=True)
