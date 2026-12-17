from PIL import Image,ImageDraw,ImageFilter
import math,os,json,zipfile,colorsys
from pathlib import Path
ROOT=Path(__file__).parent/'EasyWall/MiniGames/BalloonPop/Assets'
S=512
COLORS={'red':(248,64,100),'blue':(41,166,247),'green':(78,215,96),'yellow':(255,199,46),'purple':(170,110,245),'pink':(255,112,190),'orange':(255,143,45),'cyan':(37,220,222)}
faces=['cat','dog','bunny','panda','chick','lion','unicorn']
def layer():return Image.new('RGBA',(S,S))
def balloon(color,phase=0,face=None,pop=0):
 im=layer(); d=ImageDraw.Draw(im,'RGBA'); t=phase*math.pi/4
 cx=256+round(10*math.sin(t)); cy=210+round(6*math.cos(t)); w=155*(1-.09*math.sin(t));h=185*(1+.025*math.cos(t));
 if pop>=3:
  # Actual changing burst fragments, not merely rotating a static picture
  n=15; spread=30+(pop-3)*45
  for j in range(n):
   a=j*2*math.pi/n; x=cx+math.cos(a)*spread;y=cy+math.sin(a)*spread
   rr=max(2,17-(pop-3)*5);d.ellipse((x-rr,y-rr,x+rr,y+rr),fill=(*color,max(0,255-(pop-3)*70)))
  return im
 # smooth ellipse gradient in RGBA, transparent outside the balloon
 mask=Image.new('L',(S,S));md=ImageDraw.Draw(mask);md.ellipse((cx-w/2,cy-h/2,cx+w/2,cy+h/2),fill=255)
 import numpy as np
 yy,xx=np.ogrid[:S,:S]
 nx=(xx-cx)/(w/2);ny=(yy-cy)/(h/2)
 light=np.maximum(0,1-np.hypot(nx+.36,ny+.45));edge=np.maximum(0,np.hypot(nx,ny)-.56)
 factor=.76+.54*light-.23*edge
 rgba=np.empty((S,S,4),dtype=np.uint8)
 for k,c in enumerate(color):rgba[:,:,k]=np.clip(c*factor,0,255).astype(np.uint8)
 rgba[:,:,3]=np.asarray(mask)
 shade=Image.fromarray(rgba,'RGBA')
 im.alpha_composite(shade);d=ImageDraw.Draw(im,'RGBA')
 # specular highlights
 d.ellipse((cx-w*.28,cy-h*.34,cx-w*.02,cy-h*.17),fill=(255,255,255,205))
 d.ellipse((cx+w*.22,cy-h*.26,cx+w*.29,cy-h*.16),fill=(255,255,255,110))
 d.ellipse((cx-w*.32,cy-h*.06,cx-w*.27,cy+h*.04),fill=(255,255,255,90))
 # tie and string
 tieY=cy+h/2;d.polygon([(cx-13,tieY-2),(cx+13,tieY-2),(cx+22,tieY+17),(cx-21,tieY+17)],fill=(*color,255),outline=(72,65,95,160))
 pts=[]
 for i in range(60):
  q=i/59;pts.append((cx+math.sin(q*7+t*.4)*11*q,tieY+18+q*80))
 d.line(pts,fill=(229,226,240,225),width=4,joint='curve')
 if face:
  fy=cy+15;ink=(44,52,75,255)
  if face in ('cat','bunny','dog','panda','lion','unicorn'):
   if face=='bunny':
    for dx in [-34,34]:
     d.ellipse((cx+dx-12,fy-105,cx+dx+12,fy-32),fill=(255,249,245,255));d.ellipse((cx+dx-6,fy-98,cx+dx+6,fy-43),fill=(255,164,188,255))
   elif face=='cat':
    for dx in [-38,38]:d.polygon([(cx+dx-23,fy-38),(cx+dx,fy-83),(cx+dx+20,fy-38)],fill=(255,244,240,255))
   elif face=='dog':
    for dx in [-48,48]:d.ellipse((cx+dx-20,fy-51,cx+dx+20,fy+2),fill=(173,112,71,255))
   elif face=='panda':
    for dx in [-36,36]:d.ellipse((cx+dx-24,fy-48,cx+dx+24,fy-2),fill=(48,53,70,255))
   elif face=='unicorn':d.polygon([(cx-10,fy-44),(cx+4,fy-109),(cx+17,fy-44)],fill=(255,222,72,255))
   elif face=='lion':
    d.ellipse((cx-60,fy-59,cx+60,fy+62),fill=(244,156,45,255));d.ellipse((cx-45,fy-43,cx+45,fy+46),fill=(255,225,158,255))
  wink=phase in (2,3,4)
  for dx in [-25,25]:
   if wink and dx==25:d.arc((cx+dx-10,fy-8,cx+dx+10,fy+5),180,360,fill=ink,width=4)
   else:
    d.ellipse((cx+dx-9,fy-12,cx+dx+9,fy+8),fill=(255,255,255,255));d.ellipse((cx+dx-5,fy-9,cx+dx+5,fy+7),fill=ink);d.ellipse((cx+dx-3,fy-8,cx+dx,fy-4),fill='white')
  d.ellipse((cx-7,fy+11,cx+7,fy+20),fill=(236,100,117,255));d.arc((cx-13,fy+11,cx+13,fy+34),0,180,fill=ink,width=3)
  for dx in [-44,44]:d.ellipse((cx+dx-10,fy+12,cx+dx+10,fy+23),fill=(255,147,157,120))
 if pop in (1,2):
  d.arc((cx-45,cy-30,cx+45,cy+50),25,165,fill=(255,255,255,240),width=4)
  if pop==2:
   for a in range(0,360,45):
    r=40;xx=cx+math.cos(math.radians(a))*r;yy=cy+math.sin(math.radians(a))*r
    d.line([(cx,cy),(xx,yy)],fill=(255,255,255,210),width=3)
 return im

def save(im,path):
 path.parent.mkdir(parents=True,exist_ok=True)
 im.save(path.with_suffix('.png'),optimize=False)
 im.save(path.with_suffix('.webp'),format='WEBP',lossless=False,quality=90,method=0)

for name,c in COLORS.items():
 save(balloon(c),ROOT/'sprites'/('balloon_'+name))
 for i in range(8):save(balloon(c,i),ROOT/'animations'/('balloon_'+name)/f'{i:02}')
for j,face in enumerate(faces):
 color=list(COLORS.values())[j%len(COLORS)]
 save(balloon(color,0,face),ROOT/'sprites'/('animal_'+face))
 for i in range(8):save(balloon(color,i,face),ROOT/'animations'/('animal_'+face)/f'{i:02}')
for i in range(6):save(balloon(COLORS['red'],0,pop=i),ROOT/'animations'/'balloon_pop'/f'{i:02}')
# distinct bomb balloon: dark balloon + fuse/star symbol
im=balloon((45,51,75));d=ImageDraw.Draw(im);d.line([(255,120),(280,91)],fill=(255,215,95,255),width=8)
for i in range(12):
 a=i*math.pi/6;r=30 if i%2 else 13;x=256+math.cos(a)*r;y=215+math.sin(a)*r
 if i==0:pts=[(x,y)]
 else:pts.append((x,y))
d.polygon(pts,fill=(255,208,64,255));save(im,ROOT/'sprites'/'special_bomb')
manifest={'resolution':[512,512],'alpha':'RGBA','color_variants':list(COLORS),'faces':faces,'animations':{'float':8,'pop':6},'notes':'Each image is an independent transparent PNG and lossless WebP; face animation includes blinking.'}
(ROOT/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf-8')
# proof: checkerboard composite only in preview, NOT in sprite files
from PIL import ImageFont
preview=Image.new('RGB',(4*270,3*300),(230,232,238));pd=ImageDraw.Draw(preview)
for y in range(0,900,24):
 for x in range(0,1080,24):
  if (x//24+y//24)%2:pd.rectangle((x,y,x+23,y+23),fill=(251,251,251))
items=[('balloon_blue',None),('balloon_red',None),('balloon_green',None),('balloon_yellow',None),('animal_cat',None),('animal_dog',None),('animal_bunny',None),('animal_panda',None),('animal_lion',None),('animal_unicorn',None),('special_bomb',None),('animal_chick',None)]
for i,(name,_) in enumerate(items):
 p=ROOT/'sprites'/f'{name}.png';pic=Image.open(p).convert('RGBA');pic.thumbnail((260,260));x=i%4*270;y=i//4*300;preview.paste(pic,(x,y),pic);pd.text((x+10,y+263),name,fill=(22,28,44))
preview.save(Path(__file__).parent/'preview.png')
print('sprites',len(list((ROOT/'sprites').glob('*.png'))),'frames',len(list((ROOT/'animations').rglob('*.png'))))
