// A screen of characters as a picture (PNG), for whoever looks at the world without a terminal: the builder, the residents' map, see.mjs. The letters are those of the panel (gpu/text.node).
import fs from 'fs';import zlib from 'zlib';import {createRequire} from 'module'
const {glyph}=createRequire(import.meta.url)('./gpu/text.node'),H=10,W=5,M=new Uint8Array(256*W*H)
for(let c=33;c<127;c++)glyph(Uint16Array.of(c),8.4,W,H,7,0,M.subarray(c*W*H,(c+1)*W*H))
// (128 and on: the cell in two by three parts, a bit for each that is lit)
for(let m=0;m<64;m++)for(let b=0;b<6;b++)if(m>>b&1)for(let y=Math.round(H*(b>>1)/3);y<Math.round(H*((b>>1)+1)/3);y++)M.fill(255,((128+m)*H+y)*W+Math.round(W*(b&1)/2),((128+m)*H+y)*W+Math.round(W*((b&1)+1)/2))
const part=(name,data)=>{const b=Buffer.alloc(data.length+12);b.writeUInt32BE(data.length);b.write(name,4,'latin1');data.copy(b,8);b.writeUInt32BE(zlib.crc32(b.subarray(4,data.length+8)),data.length+8);return b}
// P: the letter in the upper byte and its colour, Q: the colour behind it; cols x rows of each
export function picture(file,P,Q,cols,rows){const line=cols*W*3+1,I=Buffer.alloc(line*rows*H)
  for(let r=0;r<rows;r++)for(let c=0;c<cols;c++){const p=P[r*cols+c],q=Q[r*cols+c],g=(p>>>24)*W*H;for(let y=0;y<H;y++){let d=(r*H+y)*line+1+c*W*3;for(let x=0;x<W;x++){const a=M[g+y*W+x]/255;for(let s=16;s>=0;s-=8)I[d++]=Math.round((p>>s&255)*a+(q>>s&255)*(1-a))}}}
  const head=Buffer.from([0,0,0,0,0,0,0,0,8,2,0,0,0]);head.writeUInt32BE(cols*W,0);head.writeUInt32BE(rows*H,4)
  fs.writeFileSync(file,Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),part('IHDR',head),part('IDAT',zlib.deflateSync(I,{level:6})),part('IEND',Buffer.alloc(0))]))}
