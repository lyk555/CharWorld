# engine/letters.json: every letter as dots, for the text laid over the world. Cells are 5x10 pixels, a sextant character holds 2x3 dots, so a letter
# forty pixels high is 16x12 dots (names) and one of fifty 20x15 (titles). {letter: [width, 4 hex digits a row, width, 5 hex digits a row]}
# A letter may sit a little higher or lower, where its strokes fall on whole rows; it gets about as many dots as it has ink.
import json,os
from multiprocessing import Pool
import numpy as np
from PIL import Image,ImageDraw,ImageFont
K=8;F={}
def font(px):
    if px not in F:F[px]=ImageFont.truetype('C:/Windows/Fonts/NotoSansSC-VF.ttf',px*K);F[px].set_variation_by_axes([430])
    return F[px]
def one(c,px,w,h):
    f=font(px);n=max(4,min(w,round(f.getlength(c)/K/px*w/2+.2)*2));best=None
    for d in(-.04,-.02,0,.02,.04):
        i=Image.new('L',(round(n/w*px*K),px*K));ImageDraw.Draw(i).text((0,round(px*K*(.86+d))),c,fill=255,font=f,anchor='ls');v=np.asarray(i.resize((n,h),Image.BOX)).astype(float)/255;k=(v*v).sum()
        if best is None or k>best[0]:best=(k,v)
    v=best[1];p=np.pad(v,1);s=v+.6*(v-(p[:-2,1:-1]+p[2:,1:-1])/2)+.3*(v-(p[1:-1,:-2]+p[1:-1,2:])/2);on=s>max(np.sort(s.ravel())[::-1][min(round(v.sum()*1.12),s.size-1)],.2)
    return[n,''.join('%0*x'%(w//4,sum(1<<(w-1-x) for x in range(n) if r[x])) for r in on)]
def both(c):return c,one(c,40,16,12)+one(c,50,20,15)
if __name__=='__main__':
    out=os.path.join(os.path.dirname(os.path.abspath(__file__)),'letters.json');chars=list(json.load(open(out,encoding='utf8')))
    with Pool(max(1,min(10,os.cpu_count()//2))) as p:L=dict(p.map(both,chars,chunksize=200))
    json.dump(L,open(out,'w',encoding='utf8'),ensure_ascii=False,separators=(',',':'))
