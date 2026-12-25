// The lines of talk.mjs and pages.mjs where the terminal shows no pictures: the same lines, in letters of dots (engine/type.mjs), on the cells of the picture itself.
import {write,em,rowsOf} from './engine/type.mjs';import {wide} from './screen.mjs';import {T} from './talk.mjs'
const LIKE={'❯':'>','✓':'*','◉':'*','◐':'*','○':'-'}
export const grid_=(cols,rows)=>({K:Math.floor((cols-2*em())/(em()>>1)),n:Math.floor((rows-2)/(rowsOf()+1))})
export function dots(m,{lines,top,edge,blink}){const{P,Q,cols:W,rows:H}=m,N=em(),LH=rowsOf(),c=N>>1,put=(x,y,ch,col)=>{if(x>=0&&x<W&&y>=0&&y<H)P[y*W+x]=(ch.charCodeAt(0)<<24|col)>>>0},row=(x,w,y,ch,col)=>{for(let i=x;i<x+w;i++)put(i,y,ch,col)}
  P.fill(0x20000000,top*W);Q.fill(T.ground,top*W);for(let i=0;i<W;i++)put(i,top,'-',edge((i+.5)/W))
  lines.forEach((q,i)=>{const y=top+2+i*(LH+1);if(q.bg)for(let j=y;j<Math.min(H,y+LH);j++)Q.fill(q.bg,j*W+N-3,j*W+W-N+3);if(q.rule)row(N,W-2*N,y+(LH>>1),'-',q.rule);for(const[x,t,k]of q.l){let a=N+x*c;for(const g of t){write(P,Q,W,H,LIKE[g]||g,a,y,k);a+=c*wide(g)}}if(q.cur!==undefined&&blink)row(N+q.cur*c,c,y+LH-1,'#',T.accent)})}
