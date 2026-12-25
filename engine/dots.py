# engine/dots.json: every letter as dots, 12 high and 12 (or 6) wide: what Windows' own SimSun carries for small sizes, dot by dot. The smallest of the
# three sizes of type.mjs; the two others are in letters.json (letters.py). {letter: [width, 3 hex digits a row x 12]}
import json,os
from PIL import Image,ImageDraw,ImageFont
f=ImageFont.truetype('C:/Windows/Fonts/simsun.ttc',12)
def one(c):
    w=12 if f.getlength(c)>9 else 6;i=Image.new('1',(12,12));ImageDraw.Draw(i).text((0,-1),c,fill=1,font=f);p=i.load() # (it hangs one dot below its line)
    return[w,''.join('%03x'%sum(1<<(11-x) for x in range(12) if p[x,y]) for y in range(12))]
if __name__=='__main__':
    d=os.path.dirname(os.path.abspath(__file__));A=set(json.load(open(os.path.join(d,'letters.json'),encoding='utf8')))|set(map(chr,range(33,127)))
    json.dump({c:one(c) for c in sorted(A)},open(os.path.join(d,'dots.json'),'w',encoding='utf8'),ensure_ascii=False,separators=(',',':'))
