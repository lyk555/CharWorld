# paint <dot height> <bin> <png> ... -> pictures of a screen of characters
import sys
from PIL import Image,ImageDraw,ImageFont
if True:
    import numpy as np
    H=int(sys.argv[2]);W=H//2;f=ImageFont.truetype('C:/Windows/Fonts/CascadiaMono.ttf',round(H*.84));M=np.zeros((256,H,W),np.float32)
    for c in range(33,127):
        i=Image.new('L',(W,H));ImageDraw.Draw(i).text((0,-1),chr(c),fill=255,font=f);M[c]=np.asarray(i)/255
    for m in range(64):
        for b in range(6):
            if m>>b&1:M[128+m][round(H*(b>>1)/3):round(H*((b>>1)+1)/3),round(W*(b&1)/2):round(W*((b&1)+1)/2)]=1
    for b,p in zip(sys.argv[3::2],sys.argv[4::2]):
        a=np.fromfile(b,np.uint32);c,r=a[:2];k=c*r;P=a[2:2+k].reshape(r,c);Q=a[2+k:].reshape(r,c);rgb=lambda v:np.stack([v>>16&255,v>>8&255,v&255],-1).astype(np.float32);m=M[P>>24][...,None];o=rgb(P)[:,:,None,None]*m+rgb(Q)[:,:,None,None]*(1-m)
        Image.fromarray(o.transpose(0,2,1,3,4).reshape(r*H,c*W,3).clip(0,255).astype(np.uint8)).save(p)
