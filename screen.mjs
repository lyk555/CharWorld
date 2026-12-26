// What the terminal shows: the world on top, drawn cell by cell, and under it a band of ordinary letters of double height.
import {createRequire} from 'module';import {Worker} from 'worker_threads';import {SIX} from './engine/type.mjs';import {zh} from './engine/tongue.mjs'
const out=process.stdout,num=Array.from({length:1000},(_,i)=>Buffer.from(String(i))),BLOCK=[];let B=Buffer.alloc(6e6);SIX.forEach((b,m)=>BLOCK[128+m]=b)

export const INK={bg:[4,7,10],dim:[92,106,106],mid:[146,158,152],lit:[236,224,190],amber:[222,178,108],text:[198,206,194],bad:[206,124,100],teal:[104,178,160]}
export const size={cols:out.columns||0,rows:out.rows||0};export const big=()=>size.rows>=70
export const wide=c=>{const k=c.codePointAt(0);return k>=0x1100&&(k<0x1200||k>=0x2e80&&k<0xa4d0||k>=0xac00&&k<0xd7a4||k>=0xf900&&k<0xfb00||k>=0xfe30&&k<0xfe70||k>=0xff00&&k<0xff61||k>=0xffe0&&k<0xffe7||k>=0x1f300)?2:1},len=s=>[...s].reduce((n,c)=>n+wide(c),0)
export const cut=(s,w)=>{if(len(s)<=w)return s;let n=0,r='';for(const c of s){n+=wide(c);if(n>w-1)return r+'…';r+=c}return r},tail=(s,w)=>{let n=0,r='';for(const c of[...s].reverse()){n+=wide(c);if(n>w)return r;r=c+r}return r}
export const wrap=(s,w)=>{const L=[];for(const p of s.split('\n')){let l='',n=0;for(const c of p){const k=wide(c);if(n+k>w&&!'，。、；：！？）》”’'.includes(c)){const m=/[\w'-]+$/.exec(l);if(/\w/.test(c)&&m?.index&&m[0].length<24){L.push(l.slice(0,m.index).trimEnd());l=m[0];n=len(l)}else{L.push(l.trimEnd());l='';n=0}if(c===' ')continue}l+=c;n+=k}L.push(l)}return L}
let bn=0,A=new Uint32Array(0),Z=new Uint32Array(0),kind=[],lines=[]
// two sheets: one is written on while the pen copies the other to the terminal
const busy=new Int32Array(new SharedArrayBuffer(4)),pen=new Worker(new URL('./pen.mjs',import.meta.url),{workerData:busy.buffer});let spare=Buffer.alloc(6e6);pen.unref();let free=()=>{};pen.on('message',b=>{spare=Buffer.from(b.buffer);free()});export const stuck=()=>!spare,whenFree=f=>free=f
const str=s=>{bn+=B.write(s,bn,'utf8')},dig=v=>{const d=num[v];for(let i=0;i<d.length;i++)B[bn++]=d[i]},sgr=(k,c)=>{B[bn++]=27;B[bn++]=91;B[bn++]=k;B[bn++]=56;B[bn++]=59;B[bn++]=50;B[bn++]=59;dig(c>>16&255);B[bn++]=59;dig(c>>8&255);B[bn++]=59;dig(c&255);B[bn++]=109},rgb=c=>`\x1b[38;2;${c[0]|0};${c[1]|0};${c[2]|0}m`,BG=`\x1b[48;2;${INK.bg.join(';')}m`
export const put=s=>{const b=Buffer.from(s);Atomics.wait(busy,0,1,400);out.write(b)}
const{page}=createRequire(import.meta.url)('./gpu/eye.node');let was=0
export const titled=()=>put(`\x1b]0;${zh('字符世界')}\x07`)
export function open(){was=page(65001);titled();put(`\x1b[?1049h\x1b[?25l\x1b[?7l\x1b[?2004h${BG}\x1b[2J`);fresh()}
// (the console lets this through to the terminal only while the keys are read raw: after setRawMode, and off again before it ends)
export const mouse=on=>put(on?'\x1b[?1000h\x1b[?1006h':'\x1b[?1006l\x1b[?1000l')
export function close(){put('\x1b[?2026l\x1b[0m\x1b[?2004l\x1b[?7h\x1b[?25h\x1b[?1049l');if(was)page(was)}
export function fresh(){const{cols,rows}=size;A=new Uint32Array(cols*rows).fill(0xffffffff);Z=new Uint32Array(cols*rows).fill(0xffffffff);kind=Array(rows).fill('');lines=[];laid=[]}
const hash=(a,b)=>{const s=Math.sin(a*127.1+b*311.7)*43758.5453;return s-Math.floor(s)}
// words on the picture are pictures too (panel.mjs' tags, {x,y,w,h,key,data}): the cells under them are not written, or they would be gone; where one was, all is written again
let laid=[];const cells=(t,cols,f)=>{for(let r=t.y;r<t.y+t.h;r++)for(let q=r*cols+t.x;q<r*cols+t.x+t.w;q++)f(q)},same=(a,b)=>a.x===b.x&&a.y===b.y&&a.key===b.key
// ---- one picture after another: where they differ the characters fall into place one by one
let from=null,since=0;export const melt=()=>{if(A.length&&!from){from={A:A.slice(),Z:Z.slice(),cols:size.cols};since=performance.now()}else if(from){from={A:A.slice(),Z:Z.slice(),cols:size.cols};since=performance.now()}}
const SAND='.:;+*o%#&'
const base=(INK.bg[0]<<16|INK.bg[1]<<8|INK.bg[2])>>>0,mix=(v,k)=>((v>>16&255)*k+INK.bg[0]*(1-k)<<16|(v>>8&255)*k+INK.bg[1]*(1-k)<<8|(v&255)*k+INK.bg[2]*(1-k))>>>0
export function dim(F){const{P,Q,cols,rows}=F
  // seen from afar the edges sink into the dark, so the eye rests on the place itself
  if(F.far>0)for(let r=0,q=0;r<rows;r++){const v=(r/rows-.47)*2;for(let x=0;x<cols;x++,q++){const u=(x/cols-.5)*2,d=u*u*.75+v*v*.6;if(d<.32)continue;const k=1-Math.min(.72,(d-.32)*.95)*F.far/(F.wide||1);P[q]=((P[q]&0xff000000)|mix(P[q],k))>>>0;Q[q]=mix(Q[q],k)}}
  if(F.fade)for(let j=0;j<F.fade;j++){const r=rows-1-j,k=(j+.5)/F.fade;for(let q=r*cols;q<r*cols+cols;q++){P[q]=((P[q]&0xff000000)|mix(P[q],k*k*(3-2*k)))>>>0;Q[q]=mix(Q[q],k*k*(3-2*k))}}}
export function world(F){const{P,Q,cols,rows}=F;bn=0;str('\x1b[?2026h\x1b[?25l');const t=from?(performance.now()-since)/1000/1.15:2;if(t>=1.15||from&&from.cols!==cols)from=null
  // a colour as good as the one before is not sent again; while everything moves, neither is one that is nearly so
  const loose=F.moves?7:4,like=(a,b)=>{const r=a>>16&255,g=a>>8&255,c=a&255,e=loose+(Math.max(r,g,c)>>(F.moves?3:5));return Math.abs(r-(b>>16&255))<=e&&Math.abs(g-(b>>8&255))<=e&&Math.abs(c-(b&255))<=e}
  // (the ground of a pane is 0x20000001: one colour from edge to edge, nothing of what was there before shines through)
  const tags=F.tags||[],hide=tags.length?new Uint8Array(cols*rows):null;for(const t of laid)if(!tags.some(o=>same(o,t)))cells(t,cols,q=>A[q]=0xffffffff);for(const t of tags)cells(t,cols,q=>{hide[q]=1;A[q]=0xffffffff})
  const end=F.foot||rows;let f=-1,b=-1,at=-2;for(let r=0;r<end;r++){if(kind[r]!=='w'){kind[r]='w';str(`\x1b[${r+1};1H\x1b#5`);A.fill(0xffffffff,r*cols,r*cols+cols);at=-2}
    for(let x=0,q=r*cols;x<cols;x++,q++){if(hide?.[q])continue;let p=P[q],g=Q[q];const flat=p===0x20000001;if(p>>>24===32||p>>>24===0)p=0x20000000
      if(from&&t<1.15){const h=hash(x,r)*.7+hash(x>>3,r>>2)*.3;if(h>t){const o=from.A[q];if(o!==0xffffffff){p=o;g=from.Z[q]}else{p=0x20000000;g=base}}else if(h>t-.09&&(from.A[q]>>>24!==P[q]>>>24||(from.Z[q]>>>18)!==(Q[q]>>>18)))p=(SAND.charCodeAt((x*7+r*3+(t*40|0))%9)<<24|(p&0xffffff?p&0xffffff:0x6f7466))>>>0}
      const c=p>>>24,was=A[q];if(was!==0xffffffff&&was>>>24===c&&(c===32||like(p,was))&&(flat?g===Z[q]:like(g,Z[q])))continue
      if(at!==q||!x){B[bn++]=27;B[bn++]=91;dig(r+1);B[bn++]=59;dig(x+1);B[bn++]=72}if(b<0||(flat?g!==b:!like(g,b))){sgr(52,g);b=g}const k=p&0xffffff;if(c!==32&&(f<0||!like(k,f))){sgr(51,k);f=k}A[q]=c===32?p:(c<<24|f)>>>0;Z[q]=b;const w=BLOCK[c];if(w)for(let i=0;i<w.length;i++)B[bn++]=w[i];else B[bn++]=c;at=q+1}}
  for(const t of tags)if(!laid.some(o=>same(o,t)))raw(`\x1b[${t.y+1};${t.x+1}H${t.data}`);laid=tags}
// ---- the band: lines of [column, text, colour], each one row high or two; only what changed is sent
export function band(top,list,cursor){if(!bn)str('\x1b[?2026h\x1b[?25l');let y=top,at=null;for(const{h,l,here}of list){const s=l.map(([x,t,c])=>`\x1b[${x+1}G${rgb(c)}${t}`).join('');if(here)at=y;if(y+h>size.rows)break;for(let r=y;r<y+h;r++){const k=h===2?(r===y?'#3':'#4'):'#5';if(kind[r]!==k||lines[r]!==s){kind[r]=k;lines[r]=s;str(`\x1b[${r+1};1H\x1b${k}${BG}\x1b[2K${s}`)}}y+=h}
  if(at!==null)str(`\x1b[${at+1};${cursor+1}H\x1b[?25h`)}
// where the terminal takes what is typed to be: the letters of an input method appear there
export const caret=(x,y)=>{if(bn)str(`\x1b[${y+1};${x+1}H\x1b[?25h`)}
// the rows from top down are somebody else's (panel.mjs): true when they have just been taken. What they send goes with the picture
export function lend(top){let n=false;for(let r=top;r<size.rows;r++)if(kind[r]!=='p'){n=true;kind[r]='p';str(`\x1b[${r+1};1H\x1b#5`)}return n}
export const raw=s=>{if(s.length>B.length-bn-2e5){const b=Buffer.alloc(bn+s.length+1e6);B.copy(b,0,0,bn);B=b}str(s)}
export function send(){if(!bn)return;str('\x1b[?2026l');const n=bn,b=B;bn=0;B=spare;spare=null;Atomics.store(busy,0,1);pen.postMessage(b.subarray(0,n),[b.buffer]);return n}
export const seen=()=>({A,Z,lines,kind,laid})
