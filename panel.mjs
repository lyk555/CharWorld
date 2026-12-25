// Real letters in a terminal whose own are five pixels wide: the lower part of the screen is a picture (sixel), drawn here with the letters Windows itself would draw
// (gpu/text.node) and sent in bands of whole cells, only those that changed and only from where they begin to differ to where they end to. One cell of the terminal is 5 x 10 pixels.
import {createRequire} from 'module';import {T} from './talk.mjs';import {wide} from './screen.mjs'
let glyph=null;try{glyph=createRequire(import.meta.url)('./gpu/text.node').glyph}catch{}
export const FONTS=[20,24,28,32],CW=5,CH=10,able=()=>!!glyph
// a letter's half width and the height of a line, for one size, as Windows Terminal takes them for the same font (24: 14 x 28); the margin left and right
export const measure=em=>({em,cw:Math.round(em*.586),lh:Math.round(em*1.172),pad:Math.round(em*.6)}),grid=(cols,rows,em)=>{const m=measure(em);return{...m,K:Math.floor((cols*CW-2*m.pad)/m.cw),n:Math.floor((rows-2)*CH/m.lh)}}
const known=new Map();function letter(c,m,bold){const k=`${m.em}${bold?'b':''}${c}`;let g=known.get(k);if(g)return g;const w=m.cw*wide(c),a=new Uint8Array(w*m.lh);if(c!==' ')glyph(Uint16Array.from({length:c.length},(_,i)=>c.charCodeAt(i)),m.em,w,m.lh,Math.round(m.lh/2+m.em*.35),bold?1:0,a);for(let i=0;i<a.length;i++)a[i]=(a[i]*15+127)/255;g={w,a};if(known.size>9000)known.clear();known.set(k,g);return g}
const shades=new Map(),shade=(f,b)=>{const k=f*0x1000000+b;let s=shades.get(k);if(!s){s=Uint32Array.from({length:16},(_,i)=>[16,8,0].reduce((v,q)=>v|Math.round((f>>q&255)*i/15+(b>>q&255)*(1-i/15))<<q,0));if(shades.size>4000)shades.clear();shades.set(k,s)}return s}
// one line as pixels
function paint(q,m,W,blink){const h=m.lh,bg=q.bg||T.ground,I=new Uint32Array(W*h).fill(T.ground);if(q.bg)for(let y=0;y<h;y++)I.fill(q.bg,y*W+m.pad-8,y*W+W-m.pad+8)
  if(q.rule)for(let j=0;j<(q.top?3:2);j++){const y=q.top?Math.round(h*.35)+j:(h>>1)+j;I.fill(q.rule,y*W+m.pad,y*W+W-m.pad)}
  for(const[col,t,c,bold]of q.l){let x=m.pad+col*m.cw;const S=shade(c,bg);for(const ch of t){const g=letter(ch,m,bold);if(x+g.w>W)break;for(let y=0,i=0;y<h;y++)for(let d=y*W+x,e=d+g.w;d<e;d++,i++)if(g.a[i])I[d]=S[g.a[i]];x+=g.w}}
  if(q.cur!==undefined&&blink){const x=m.pad+q.cur*m.cw,y0=Math.round(h/2-m.em*.58),y1=Math.round(h/2+m.em*.58);const e=m.cw*(q.over||1);if(x+e<=W)for(let y=y0;y<y1;y++)for(let d=y*W+x;d<y*W+x+e;d++)I[d]=I[d]===bg?T.ink:mixDark(I[d])}return I}
const mixDark=v=>v===T.ink?T.ground:v
// pixels as sixels: each is two of the terminal's own wide and high, which counts ten by twenty to a cell
const EMPTY=new Uint8Array(0);let bits=[];function sixels(I,W,x0,x1,h,row){const w=x1-x0,reg=new Map(),idx=new Uint8Array(w*h);let last=-1,at=0;for(let y=0,i=0;y<h;y++)for(let d=y*W+x0,e=d+w;d<e;d++,i++){const c=I[d];if(c!==last){at=reg.get(c);if(at===undefined){at=Math.min(255,reg.size);reg.set(c,at)}last=c}idx[i]=at}
  const out=[`\x1b[${row};${x0/CW+1}H\x1bP0;1;0q"2;1;${w*2};${h}`];for(const[c,k]of reg)out.push(`#${k};2;${Math.round((c>>16&255)/2.55)};${Math.round((c>>8&255)/2.55)};${Math.round((c&255)/2.55)}`)
  for(let y=0;y<h;y+=6){const used=new Set();for(let j=0;j<6&&y+j<h;j++){const b=1<<j;for(let x=0,i=(y+j)*w;x<w;x++,i++){const k=idx[i];if(!used.has(k)){used.add(k);if(!bits[k]||bits[k].length<w)bits[k]=new Uint8Array(w);else bits[k].fill(0,0,w)}bits[k][x]|=b}}
    for(const k of used){const v=bits[k];let s='#'+k;for(let x=0;x<w;){const c=v[x];let e=x+1;while(e<w&&v[e]===c)e++;if(e===w&&!c)break;const r=(e-x)*2,ch=String.fromCharCode(63+c);s+=r<4?ch.repeat(r):`!${r}${ch}`;x=e}out.push(s,'$')}out.push('-')}
  out.push('\x1b\\');return out.join('')}
let keys=[],F=null,P=null,how='';const BAND=4;export const forget=()=>{keys=[];how=''}
// what has to be sent so that the panel, whose first row is top, shows these lines; edge: how bright its upper rim is at each part of its width
export function show(lines,{cols,rows,top,em,blink,edge}){const m=measure(em),W=cols*CW,R=1+Math.ceil(lines.length*m.lh/CH),k=`${cols} ${rows} ${top} ${em} ${lines.length}`,out=[],dirty=new Uint8Array(R);let all=false
  if(how!==k){how=k;keys=[];all=true;F=new Uint32Array(W*R*CH).fill(T.ground);P=new Uint32Array(W*R*CH);dirty.fill(1);const c=T.ground;for(let r=top+R;r<rows;r++)out.push(`\x1b[${r+1};1H\x1b[48;2;${c>>16&255};${c>>8&255};${c&255}m\x1b[K`);out.push('\x1b[0m')}
  const E=Array.from({length:64},(_,i)=>edge((i+.5)/64)),e=E.join();if(keys[0]!==e){keys[0]=e;for(let x=0;x<W;x++)F[x]=F[W+x]=E[Math.min(63,Math.floor(x/W*64))];dirty[0]=1}
  lines.forEach((q,i)=>{const key=JSON.stringify([q.l,q.bg,q.rule,q.top,q.cur,q.cur===undefined?0:blink]);if(keys[i+1]===key)return;keys[i+1]=key;const y=CH+i*m.lh;F.set(paint(q,m,W,blink),y*W);for(let r=Math.floor(y/CH);r*CH<y+m.lh;r++)dirty[r]=1})
  // the cells of a row that changed
  const span=r=>{if(!dirty[r])return null;if(all)return[0,W];let a=W,b=0;for(let y=r*CH;y<r*CH+CH;y++){const o=y*W;let x=0;while(x<a&&F[o+x]===P[o+x])x++;a=Math.min(a,x);x=W;while(x>b&&F[o+x-1]===P[o+x-1])x--;b=Math.max(b,x)}return a<b?[Math.floor(a/CW)*CW,Math.ceil(b/CW)*CW]:null}
  for(let r=0;r<R;){const s=span(r);if(!s){r++;continue}let n=1;for(;n<BAND&&r+n<R;n++){const t=span(r+n);if(!t)break;s[0]=Math.min(s[0],t[0]);s[1]=Math.max(s[1],t[1])}
    const I=F.subarray(r*CH*W,(r+n)*CH*W);out.push(sixels(I,W,s[0],s[1],n*CH,top+1+r));P.set(I,r*CH*W);r+=n}
  return out.join('')}
// a few words on the picture: the same letters on a dark ground, w x h cells
const made=new Map();export function tag({s,col,a,w,h},em){const k=`${em} ${col} ${a} ${w} ${s}`;let g=made.get(k);if(!g){const m=measure(em),W=w*CW,I=new Uint32Array(W*h*CH).fill(T.ground),c=[16,8,0].reduce((v,b)=>v|Math.round((col>>b&255)*a+(T.ground>>b&255)*(1-a))<<b,0),n=[...s].reduce((n,c)=>n+wide(c),0);I.set(paint({l:[[0,s,c]]},{...m,pad:Math.max(0,W-n*m.cw>>1)},W,false),(h*CH-m.lh>>1)*W);const d=sixels(I,W,0,W,h*CH,1);if(made.size>600)made.clear();made.set(k,g={key:k,data:d.slice(d.indexOf('H')+1),I,W})}return g}
// the panel as it stands, for a look at it without a terminal
export const picture=()=>({had:F?[{I:F}]:[],how})
