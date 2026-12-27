# Small pictures for the workshop: faceplates, kits and scope themes. Usage: swatches.py <project root>
import sys, numpy as np
from PIL import Image, ImageDraw, ImageFilter
R=sys.argv[1]+'/Assets/Overwound/'; W,H=192,90; k=4
out=lambda im,n: im.convert('RGB').resize((W,H),Image.LANCZOS).save(R+'Resources/UI/swatch_'+n+'.png')
y,x=np.mgrid[0:H*k,0:W*k]/(H*k); light=(1.15-.55*(x*.35+y*.6))[...,None]
def plate(rgb,grain=0,seed=1):
    r=np.random.default_rng(seed); g=np.repeat(r.normal(0,grain,(H*k,1)),W*k,1)[...,None] if grain else 0
    return Image.fromarray(np.clip((np.array(rgb)*(light+g)),0,255).astype('uint8'))
w=Image.open(R+'Textures/walnut_albedo.png').convert('RGB').crop((100,100,100+W*3,100+H*3)).resize((W*k,H*k)); out(Image.fromarray(np.clip(np.asarray(w)*light*1.25,0,255).astype('uint8')),'walnut')
out(plate((176,177,178),.05),'aluminium'); out(plate((219,206,178)),'ivory'); out(plate((52,56,66)),'midnight')
def scope(name,col,fill):
    im=Image.new('RGB',(W*k,H*k),(9,8,7)); d=ImageDraw.Draw(im)
    for r in range(11):
        t=r/10; xs=np.linspace(-20,W*k+20,160); base=H*k*(.38+.60*t); u=xs/(W*k)
        h=H*k*(.50*np.exp(-((u-.36)/.11)**2)*np.exp(-((t-.55)/.3)**2)+.34*np.exp(-((u-.74)/.08)**2)*np.exp(-((t-.75)/.25)**2))
        p=list(zip(xs,base-h)); c=tuple(int(v*(.35+.65*t)) for v in col)
        d.polygon(p+[(W*k,H*k+9),(0,H*k+9)],fill=tuple(int(v*.10) for v in col) if fill else (9,8,7)); d.line(p,fill=c,width=5)
    g=im.filter(ImageFilter.GaussianBlur(10)); out(Image.fromarray(np.clip(np.asarray(im)*1.0+np.asarray(g)*.8,0,255).astype('uint8')),name)
scope('ribbon',(255,158,58),1); scope('cyan',(80,225,232),1); scope('contour',(226,222,205),0)
def wave(name,f):
    im=Image.new('RGB',(W*k,H*k),(24,20,17)); d=ImageDraw.Draw(im); n=W*k
    for i in range(0,n,2*k+4):
        t=i/n; a=abs(f(t))*H*k*.44+3; d.rounded_rectangle([i,H*k/2-a,i+2*k,H*k/2+a],4,fill=(236,206,150))
    out(im,name)
wave('studio',lambda t: np.exp(-t*4.5)*(1-.35*np.sin(t*40)**2) if t>.04 else 0)
wave('modular',lambda t: (np.exp(-((t*4)%1)*4)*(1-.18*int(t*4))) )
wave('glass',lambda t: np.exp(-t*1.6)*(.55+.45*np.cos(t*26)) if t>.04 else 0)
wave('mellotron',lambda t: min(1,t*4)*min(1,(1-t)*3)*(.72+.12*np.sin(t*44)))
