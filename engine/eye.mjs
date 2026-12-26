// The world as tables for the graphics card (gpu/eye.hlsl reads them), and one word that draws a whole screen of characters.
import fs from 'fs';import {createRequire} from 'module'
import {prims,lights,within,clamp,MT} from './solid.mjs'
import {land} from './melt.mjs'
import {PARTS,GREW,B,GR,KINDS,SIZE,TILE,NT,TOP,inTile,low,high,edge,no,whole,blocksAt,squaresOf,need,attend,turned,hills,solids} from './world.mjs'
import {Pool} from './pool.mjs'
import {R,U,V,FAR,MOODS,dot} from './view.mjs'
import {skin} from './flesh.mjs'
import {sheet,news} from './sprite.mjs'
import './cast.mjs'
import {stuffOf} from './cut.mjs'
const G=createRequire(import.meta.url)('../gpu/eye.node'),SOLID=0,HOLE=1,MATTER=2,LAMP=3,GLYPH=4,KIND=5,GROUND=6,VOX=7,CUT=8,LIMB=9,FIGURE=10,FLESH=11,PIECE=12,LIST=13,LAND=14,ORDER=15,WEAR=22,BURN=23,SHEET=24
export const card=G.open();G.put(SHEET,sheet,4)
const table=(n,size)=>{const b=new ArrayBuffer(Math.max(1,n)*size*4);return{f:new Float32Array(b),i:new Int32Array(b),u:new Uint32Array(b)}},send=(slot,t,size)=>G.put(slot,t.f,size*4)
// ---- which characters a stone, a board, a leaf is written with, dark to bright. Floors lie flat, one wall is woven, the other stands upright: so one sees which way a stone faces
const SETS={sett:".,:;coaeq0",earth:"`.,:;oaeqQ",stone:'.:;:=;+=x+#',dressed:'.:-:=-+=+#',marble:'.:-:=~+=o#',sand:'.:;,=;+x+#',glyph:'.:;-=+xo%#',band:'.-:==-+=n#',slate:'.-_~=^-=~#',clay:'.-~u=n~un#',copper:'.:|(|)|I)#',gold:'.:*+o*%$8@',wood:".-=|=I=IHH",door:'.|=|I|HIHH',glass:'.:o*%o&8#@',warm:'.:+=#+##HH',leaf:"'`*&;*%&8@",oak:"'`*&c*%&8@",reveal:'.:::==++xx',cap:'.,:;:coxo%',red:'.:"~"~x%##',flute:'.||||I|I|H',iron:'.:!|!|I|HH',bark:'.;|)|(|HHH',x:'.:-;~;+x%#',thatch:".'/\\|/x\\%#"}
const FACE={stone:['.,_-~-=~=#','.:;:+;x+%#','.:!;|i|lH#'],dressed:['.,_-~-=~=#','.:-:+=+x%#','.:!:|!|IH#'],marble:['.,_-~-=~o#','.:;:+:+xo#','.:!:|!|IH#'],sand:['.,_-~-=~x#','.:;,+;x*%#',".:!;|i|lH#"],glyph:['.,_-~-=~x#','.:;^+?x&%#','.:!;?i&lH#'],band:['.,_-~-=~n#','.-_-==-+=#','.:!:|!|IH#']}
const BURNS=new Set(['wood','plant','plant_dead','cloth','food','oil'])
const setOf=(m,face)=>{if(!FACE[m]&&!MT[m])return SETS[m]||FACE.stone[0];const t=MT[m];return t&&(t.glyphs?.length>=10?t.glyphs:t.pattern==='planks'&&face||t.pattern==='tiles'||t.pattern==='thatch'?SETS[{planks:'wood',tiles:'clay',thatch:'thatch'}[t.pattern]]:t.glow?SETS.warm:0)||(FACE[m]||FACE.stone)[face]}
// ---- materials: the ones the shader knows by number, then the world's own
const OWN='stone dressed marble flute frieze ped sand glyph band slate clay copper gold wood door iron red dark reveal cap lamp candle leaf oak bark water glass warm'.split(' '),PATTERN=['plain','blocks','planks','tiles','thatch','frame','paper','cloth','speckle'],ROUGH={stone:.95,dressed:.5,marble:.42,flute:.4,sand:.8,glyph:.55,band:.7,frieze:.5,ped:.6,slate:.5,clay:.4,wood:.4,bark:1}
const names=[...OWN,'x',...Object.keys(MT).filter(m=>!OWN.includes(m)&&m!=='x')],known=new Map(names.map((n,i)=>[n,i])),idOf=m=>{if(m===null||m===undefined)return-1;let i=known.get(m);if(i===undefined){i=names.push(m)-1;known.set(m,i)}return i}
// which lamps shine on a square: the list begins with where each square's lamps begin, then come their numbers; after them the bricks' pieces
function lampsBySquare(){const sq=v=>Math.max(0,Math.min(NT-1,Math.floor((v+B)/TILE))),M=NT*NT,by=new Map();lights.forEach((l,i)=>{for(let z=sq(l.p[2]-l.r);z<=sq(l.p[2]+l.r);z++)for(let x=sq(l.p[0]-l.r);x<=sq(l.p[0]+l.r);x++){const t=z*NT+x;by.has(t)?by.get(t).push(i):by.set(t,[i])}});const L=[];let at=M+1;for(let t=0;t<=M;t++){L.push(at);at+=by.get(t)?.length||0}for(let t=0;t<M;t++)for(const i of by.get(t)||[])L.push(i);return L}
// a table on the card that things come into and go from; the same is kept here, to be sent again when it has to grow. base: what lies before them and stays
class Shelf{constructor(slot,size,n,base=0){Object.assign(this,{slot,size,base,t:table(base+n,size),anew:true});this.pool=new Pool(n,m=>this.widen(m))}
  widen(m){const t=table(this.base+m,this.size);t.u.set(this.t.u);this.t=t;this.anew=true}
  take(n){return this.base+this.pool.take(n)}give(a,n){this.pool.give(a-this.base,n)}
  send(a=0,n=0){const s=this.size;if(this.anew){this.anew=false;send(this.slot,this.t,s)}else if(n)G.patch(this.slot,this.t.f.subarray(a*s,(a+n)*s),a*s*4)}}
const lamps_=lampsBySquare(),SO=new Shelf(SOLID,68,prims.length),HO=new Shelf(HOLE,12,1024),PI=new Shelf(PIECE,56,1024),LI=new Shelf(LIST,1,4096,lamps_.length);LI.t.u.set(lamps_);let knot=0,sent=0
// the solids that have come (a part of a block): their rows, their openings, the pieces of what is melted together, and which of them each brick has to ask
function shelve(part){const{a:from,n}=part,mine=prims.slice(from,from+n),H=mine.flatMap(p=>p.holes||[]),bits=[],of=new Map(),list=[];for(const p of mine)if(p.k===3)for(const b of p.list)if(!of.has(b)){of.set(b,bits.length);bits.push(b)}
  const ha=HO.take(H.length),pa=PI.take(bits.length),la=LI.take(mine.reduce((n,p)=>n+(p.k===3?p.list.length:0),0)),h=HO.t,t=SO.t;H.forEach((q,i)=>{const o=(ha+i)*12;h.f.set([q.u,q.v,q.w,q.h??0,q.deep],o);h.u[o+5]={'|':0,n:1,o:3}[q.k]??2;h.u[o+6]=q.ax||0;h.f[o+7]=q.side||0;h.i[o+8]=idOf(q.m)})
  let k=ha;mine.forEach((p,j)=>{const o=(from+j)*68,f=t.f,M=p.M;f.fill(0,o,o+68);f.set([p.ox,p.oy,p.oz],o);t.u[o+3]=p.k;f.set([M[0],M[1],M[2],p.hw||0,M[3],M[4],M[5],p.hd||0,M[6],M[7],M[8],p.h||0],o+4);f.set(p.lb.slice(0,3),o+16);t.i[o+19]=idOf(p.m);f.set(p.lb.slice(3),o+20);t.i[o+23]=idOf(p.m2);t.u[o+24]=k;t.u[o+25]=p.holes?.length||0;k+=p.holes?.length||0;t.u[o+26]=p.g||0;t.u[o+27]=p.k===3?(p.full?1:0):p.n||0
    if(p.k===3){t.u[o+24]=la+list.length;t.u[o+25]=p.list.length;for(const b of p.list)list.push(pa+of.get(b));for(let i=0;i<p.list.length;i++)if(p.list[i+1]?.g!==p.list[i].g)list[list.length-p.list.length+i]|=1<<31}
    f.set(p.k===1?[p.r0,p.r1,0,p.f||0]:p.k===2?[p.rx,p.ry,p.rz,p.lo]:p.k===3&&p.rough?[p.rough.a,1/p.rough.s,p.rough.sure,0]:[p.slope||0,0,p.k===3?1:0,0],o+28);f.set([...(p.c||[.7,.7,.7]),p.folds||0,...(p.tint||[1,1,1]),p.ribs||0,p.leaf||0,p.c?1:0],o+32);if(p.pl)f.set(p.pl.subarray(0,24),o+44)})
  const q=PI.t,line=new Map();bits.forEach((b,i)=>{const o=(pa+i)*56,f=q.f;f.fill(0,o,o+56);f.set([...b.o,0,...b.M.slice(0,3),b.sure,...b.M.slice(3,6),b.k,...b.M.slice(6,9),0],o);q.u[o+3]=b.t;q.i[o+15]=idOf(b.m);if(!line.has(b.g))line.set(b.g,++knot);f.set(b.t===3?[b.r0,b.r1,b.h,b.flat,0,0,b.A,b.B]:[b.r0||0,b.r1||0,b.h||0,b.sides||0],o+16);q.u[o+20]=line.get(b.g);q.u[o+21]=(b.cut?1:0)|(b.half?2:0)|(b.c?4:0)|(!b.bend&&!b.twist&&(b.t===3?b.flat===1:b.t===2?Math.abs(b.r0-b.r1)<1e-6:b.t===1&&!b.sides)?8:0);f.set([...(b.c||[.7,.7,.7]),b.round||0,...(b.tint||[1,1,1]),0,b.twist||0,b.bend||0],o+24);if(b.pl){f.set(b.pl.slice(0,20),o+36);q.u[o+34]=b.pl.length/4}})
  LI.t.u.set(list,la);Object.assign(part,{ha,hn:H.length,pa,pn:bits.length,la,ln:list.length});SO.send(from,n);HO.send(ha,H.length);PI.send(pa,bits.length);LI.send(la,list.length)}
{  const N=land.N,M=N*N,ld=new Float32Array(4+M+(land.h?.length||0));ld.set([land.n,land.from,N,land.h?land.q:0]);if(land.h){ld.set(land.at,4);ld.set(land.h,4+M)}G.put(LAND,ld,4)}
// (a matter that nobody named before may come with a block)
function matters(){if(sent===names.length)return;sent=names.length;const m=table(names.length+4,28),row=(i,type,flags,T,set)=>{const o=i*28,p=T.pattern;m.u[o]=type;m.u[o+1]=flags;m.f.set([T.w||{planks:.24,frame:1.3,paper:.42,cloth:9}[p]||1,T.h||{thatch:.7,frame:1.45}[p]||.5,...(T.color||[.7,.7,.7]),T.dark??.55,...(T.beam||[.23,.155,.105]),T.vary??.3,T.r||0,T.glow||0],o+2);for(let f=0;f<3;f++){const s=set(f);for(let j=0;j<10;j++)m.u[o+16+f*4+(j>>2)]|=s.charCodeAt(j)<<(j&3)*8}}
  names.forEach((n,i)=>{const T=MT[n],w=OWN.indexOf(n);row(i,w>=0?w:T?50+Math.max(0,PATTERN.indexOf(T.pattern)):40,(T?.color?1:0)|(T?.across?2:0)|(T?4:0)|(ROUGH[n]?8:0)|(BURNS.has(stuffOf(n))?16:0),{...T,r:ROUGH[n]||(T?T.rough??.5:0)},f=>setOf(n,f))});['sett','sett','wood','earth'].forEach((n,j)=>row(names.length+j,40,0,{},()=>SETS[n]));send(MATTER,m,28)}
{  const GL=[];JSON.parse(fs.readFileSync(new URL('./font.json',import.meta.url))).forEach((m,i)=>{const a=m.reduce((x,y)=>x+y)/32,z=m.map(x=>x-a),v=z.reduce((s,x)=>s+x*x,0);if(v>.02&&!'@QMWB'.includes(String.fromCharCode(i+32)))GL.push([i+32,z.map(x=>x/Math.sqrt(v)),m])});const g=table(GL.length,65);GL.forEach(([c,z,m],i)=>{g.u[i*65]=c;g.f.set(z,i*65+1);g.f.set(m,i*65+33)});send(GLYPH,g,65);var glyphs=GL.length
  const keys=Object.keys(GR),r=table(keys.length,4);keys.forEach((k,i)=>r.f.set([...GR[k].c,[',',':','~','=','.'].indexOf(GR[k].k)],i*4));send(GROUND,r,4);const many=PARTS.length>1?PARTS.length:0,k=table(KINDS.length+many*6,1);KINDS.forEach((c,i)=>k.u[i]=keys.indexOf(c));if(many)PARTS.forEach((q,i)=>k.f.set([q.x0,q.z0,q.x1,q.z1,...q.at],KINDS.length+i*6));send(KIND,k,1);var parts=[many,KINDS.length];G.put(FLESH,skin(),16)}
// ---- solid or not, by half metres: for what light can pass and how much sky a place sees. A square is worked out when it is first looked at:
// two numbers for every square (where its bits begin; how many half metres high it is, and at which half metre it begins), then the bits.
// When they fill the room they may take, all are forgotten and those in sight are worked out again: so there is no end to how far one can walk
const VN=B*4,Y0=Math.floor(land.low),SQ=TILE*2,made=new Uint8Array(NT*NT);let vox=new Uint32Array(Math.max(1<<19,NT*NT*4)),used=NT*NT*2,all=false,most=Math.max(1<<26,NT*NT*8)
function carve(t){made[t]=1;const X0=t%NT*SQ,Z0=(t/NT|0)*SQ,L=[];let top=0,base=1e9;for(const i of inTile(t)){const p=prims[i];if(p.leaf||p.soft||p.k===1&&Math.max(p.r0,p.r1)<.2||p.m==='lamp'||p.m==='candle')continue;L.push(p);base=Math.min(base,Math.max(0,Math.floor((p.bb[1]-Y0)*2)));top=Math.max(top,Math.floor((p.bb[4]-Y0)*2)+1)}const H=top-base;if(!L.length||H<1)return true;const n=SQ*SQ*H/32;if(used+n>most&&used>NT*NT*2){made.fill(0);vox.fill(0);used=NT*NT*2;all=true;return false}if(used+n>vox.length){const v=new Uint32Array(Math.max(vox.length*2,used+n));v.set(vox);vox=v;all=true}const at=used*32
  for(const p of L){const b=p.bb;for(let z=Math.max(Z0,(b[2]+B)*2|0);z<=Math.min(Z0+SQ-1,(b[5]+B)*2);z++)for(let x=Math.max(X0,(b[0]+B)*2|0);x<=Math.min(X0+SQ-1,(b[3]+B)*2);x++)for(let y=Math.max(0,Math.floor((b[1]-Y0)*2)),e=(b[4]-Y0)*2;y<=e&&y<top;y++){const i=((z-Z0)*SQ+x-X0)*H+y-base,w=used+(i>>>5);if(!(vox[w]>>>(i&31)&1)&&within(p,x/2-B+.25,y/2+.25+Y0,z/2-B+.25,.06))vox[w]|=1<<(i&31)}}
  vox[t*2]=used;vox[t*2+1]=H|base<<16;if(!all){G.patch(VOX,vox.subarray(used,used+n),used*4);G.patch(VOX,vox.subarray(t*2,t*2+2),t*8)}used+=n;return true}
G.put(VOX,vox,0)
// the squares that are looked at and have not been worked out: the nearest to the middle first, for as long as there is patience (ms)
export let waiting=0;function carveSeen(T,patience,ma,mb,again){let L=[];for(let t=0;t<T.length;t++)if(T[t]&&!made[t])L.push(t);waiting=L.length;if(!waiting)return;if(patience<1e6&&L.length>1){const d=L.map(t=>{const x=(t%NT+.5)*TILE-B,z=((t/NT|0)+.5)*TILE-B;return Math.hypot(R[0]*x+R[2]*z-ma,(U[0]*x+U[2]*z-mb)*1.6)}),o=L.map((_,i)=>i).sort((a,b)=>d[a]-d[b]);L=o.map(i=>L[i])}
  const t0=performance.now();for(const t of L){if(!whole(t)){if(patience<1e6){for(const b of blocksAt(t))b.wish=true;continue}const x=t%NT*TILE-B,z=(t/NT|0)*TILE-B;need(x,z,x+TILE,z+TILE)}if(!carve(t)){if(again)most*=2;if(patience>=1e6)return carveSeen(T,patience,ma,mb,true);waiting=-1;break}waiting--;if(performance.now()-t0>patience)break}if(all){G.put(VOX,vox,0);all=false}}
// ---- one way of looking, and the shadow of the sun or the moon seen from where it stands
const cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]],view=table(6,4),now=table(12,4),REACH=2*FAR+20
const set=(r,u,v,s,a0,b0,w,h,g,gap=[0,0,0,0])=>{view.f.set([...r,s,...u,a0,...v,b0,w,h,FAR,REACH],0);view.i[16]=g;view.f[17]=GREW;view.f.set(gap,20)};let shade=-1,sr,su,sd
// ---- which squares a rectangle of the picture (across a0 to a1, up b0 to b1) meets, seen along r and u
function squares(r,u,a0,a1,b0,b1,out){let n=0;for(let z=0,t=0;z<NT;z++){const z0=z?z*TILE-B:edge[1],z1=z<NT-1?(z+1)*TILE-B:edge[3];for(let x=0;x<NT;x++,t++){let on=0;if(high[t]>=low[t]){const x0=x?x*TILE-B:edge[0],x1=x<NT-1?(x+1)*TILE-B:edge[2],X=(x0+x1)/2,Z=(z0+z1)/2,Y=(low[t]+high[t])/2,ex=(x1-x0)/2,ez=(z1-z0)/2,ey=(high[t]-low[t])/2,a=r[0]*X+r[1]*Y+r[2]*Z,ea=Math.abs(r[0])*ex+Math.abs(r[1])*ey+Math.abs(r[2])*ez;if(a+ea>=a0&&a-ea<=a1){const b=u[0]*X+u[1]*Y+u[2]*Z,eb=Math.abs(u[0])*ex+Math.abs(u[1])*ey+Math.abs(u[2])*ez;if(b+eb>=b0&&b-eb<=b1)on=1}}out[t]=on;n+=on}}return n}
// what is melted is drawn from the front to the back, so that what stands behind costs nothing; the other solids keep their order (where two faces lie in one plane the first one shows)
let order,soft,mid,flag,taken,line_=new Uint32Array(0),line2=line_,faced=null,hard=0,melted=0
// only the solids of these squares are drawn
// what somebody has carried off is not there: neither it nor its shadow
let anew=false,had=-1;export const absent=(ids,on)=>{for(const i of ids)taken[i]=on?1:0;shade=-1;anew=true}
// took: how long that was the last time (ms)
export let took=0;const heap=new Uint32Array(2049),BITS=32-Math.clz32(solids);function gather(T){const t0=performance.now();flag.fill(0);if(line_.length<flag.length){line_=new Uint32Array(flag.length);line2=new Uint32Array(flag.length)}let n=0;for(let t=0;t<T.length;t++)if(T[t])for(const i of inTile(t))if(!flag[i]){flag[i]=1;if(!taken[i])line_[n++]=i}
  // (by their numbers, eleven bits at a time from the lowest: a sort that compares takes five times as long)
  for(let s=0;s<BITS;s+=11){heap.fill(0);for(let k=0;k<n;k++)heap[(no[line_[k]]>>>s&2047)+1]++;for(let k=0;k<2048;k++)heap[k+1]+=heap[k];for(let k=0;k<n;k++){const i=line_[k];line2[heap[no[i]>>>s&2047]++]=i}[line_,line2]=[line2,line_]}
  hard=melted=0;for(let k=0;k<n;k++){const i=line_[k];if(prims[i].k===3)soft[melted++]=i;else order[hard++]=i}faced=null;took=performance.now()-t0}
function arrange(v){if(faced&&(!melted||dot(faced,...v)>.99))return;faced=[...v];const n=melted,at=new Uint32Array(2049),q=new Uint16Array(n),far=B*2.6,o=hard;for(let i=0;i<n;i++){const j=soft[i]*3,d=v[0]*mid[j]+v[1]*mid[j+1]+v[2]*mid[j+2];at[(q[i]=clamp((d+far)/far*1024|0,0,2047))+1]++}for(let i=0;i<2048;i++)at[i+1]+=at[i];for(let i=0;i<n;i++)order[o+at[q[i]]++]=soft[i];if(hard+n)G.patch(ORDER,order.subarray(0,hard+n),0)}
attend({grown:n=>{const to=(T,k=1)=>{const a=new T(n*k);return a};order=to(Uint32Array);soft=to(Uint32Array);flag=to(Uint8Array);const m=to(Float32Array,3),g=to(Uint8Array);if(mid){m.set(mid);g.set(taken)}mid=m;taken=g;if(SO.t.f.length<n*68)SO.widen(n);G.put(ORDER,order,4);anew=true},
  come:part=>{shelve(part);for(let i=part.a;i<part.a+part.n;i++){const b=prims[i].bb;taken[i]=0;if(prims[i].k===3)for(let k=0;k<3;k++)mid[i*3+k]=(b[k]+b[k+3])/2}},
  go:part=>{if(!anew)for(let i=part.a;i<part.a+part.n;i++)if(flag[i]){anew=true;break}HO.give(part.ha,part.hn);PI.give(part.pa,part.pn);LI.give(part.la,part.ln);if(!part.k)for(const t of squaresOf(part.b))made[t]=0}})
for(const s of[SO,HO,PI,LI])s.send();matters()
// what the weather leaves on the town and the fire makes of it (engine/air.mjs fills them); burnt: the shadows are laid again, for the sun comes through what is gone
G.put(WEAR,new Uint32Array(64),4);G.put(BURN,new Uint32Array(8),4)
export const wear=(t,at)=>at===undefined?G.put(WEAR,t,4):G.patch(WEAR,t,at*4),burn=t=>{G.put(BURN,t,4);shade=-1}
// a lamp or a hearth that is out gives no light
export const kindle=(i,on)=>G.patch(LAMP,new Float32Array([on?lights[i].r:.001]),i*32+12)
// ---- the shadow of the sun or the moon. A small place has one sheet that covers it whole; in a wide one the sheet lies where one looks, and is laid anew
// when one has gone to the end of it. The wider the view, the wider its threads
const FINE=.085,SMALL=B*2.1/FINE<=4096;let SR=FINE,SN=SMALL?Math.ceil(B*2.1/FINE):4096,ca=0,cb=0;const seen=new Uint8Array(NT*NT),want=new Uint8Array(NT*NT),lit=new Uint8Array(NT*NT)
// (while the hours fly by the shadow follows ten times a second and no more)
// stale: solids have come into the picture since. The sheet is laid again where it lay, so that the edges of the shadows stay as they are
let laid=0,stale=false;function sun(M,a0,a1,b0,b1){const clock=performance.now(),turned=shade!==M.key&&(typeof M.key==="number"||shade===-1||clock-laid>100);if(turned){laid=clock;shade=M.key;const s=M.sun,q=cross([0,1,0],s),n=Math.hypot(...q);sr=q.map(v=>v/n);su=cross(s,sr);sd=s.map(v=>-v)}const old=stale;stale=false;if(SMALL){if(!turned&&!old)return false}else{
    // what is in the picture, as the sun sees it: the ground, and every square between the heights that show
    let p0=1e9,p1=-1e9,q0=1e9,q1=-1e9;const add=(x,y,z)=>{const p=sr[0]*x+sr[1]*y+sr[2]*z,q=su[0]*x+su[1]*y+su[2]*z;if(p<p0)p0=p;if(p>p1)p1=p;if(q<q0)q0=q;if(q>q1)q1=q};for(const a of[a0,a1])for(const b of[b0,b1]){const t=-(U[1]*b)/V[1];add(Math.max(-B,Math.min(B,R[0]*a+U[0]*b+V[0]*t)),0,Math.max(-B,Math.min(B,R[2]*a+U[2]*b+V[2]*t)))}
    for(let t=0;t<want.length;t++)if(want[t]){const x=t%NT,z=t/NT|0,x0=x*TILE-B,z0=z*TILE-B,u=U[0]*(x0+TILE/2)+U[2]*(z0+TILE/2),e=(Math.abs(U[0])+Math.abs(U[2]))*TILE/2,y0=Math.max(low[t],(b0-u-e)/U[1]),y1=Math.min(high[t],(b1-u+e)/U[1]);if(y1<y0)continue;for(const y of[y0,y1])for(let i=0;i<4;i++)add(x0+(i&1)*TILE,y,z0+(i>>1)*TILE)}
    const wide=Math.max(p1-p0,q1-q0)+2;let s=FINE;while(SN*s<wide*1.2)s*=2;const h=SN*SR/2-2;if(!turned&&SR>=s&&SR<=s*2&&p0>=ca-h&&p1<=ca+h&&q0>=cb-h&&q1<=cb+h){if(!old)return false}else{SR=s;ca=Math.round((p0+p1)/2/SR)*SR;cb=Math.round((q0+q1)/2/SR)*SR}}
  const h=SN*SR/2;if(SMALL)lit.fill(1);else squares(sr,su,ca-h,ca+h,cb-h,cb+h,lit);gather(lit);set(sr,su,sd,SR,ca-h-SR/2,cb+h+SR/2,SN,SN,-1);arrange(sd);G.sun(view.f,now.f,SN,hard+melted);return true}
{const t=table(lights.length,8);lights.forEach((l,i)=>{t.f.set([...l.p,l.r,...l.c],i*8);t.u[i*8+7]=l.glass?1:0});send(LAMP,t,8)}
const wide=lights.filter(l=>l.r>TILE)
const beside=(T,out)=>{for(let z=0,t=0;z<NT;z++)for(let x=0;x<NT;x++,t++){let on=0;for(let j=Math.max(0,z-1);j<=Math.min(NT-1,z+1)&&!on;j++)for(let i=Math.max(0,x-1);i<=Math.min(NT-1,x+1);i++)if(T[j*NT+i]){on=1;break}out[t]=on}}
const ring=new Uint8Array(NT*NT);let looked=''
let out=new Uint32Array(0),limbs=table(256,32),figs=table(64,16),sizes=new Int32Array(256)
// somebody came whose clothes have colours nobody wore before
export const dyed=()=>G.put(FLESH,skin(),16)
// everything on one screen. cam: which character of the world stands in the corner; cuts: how high each solid still stands (or null); gap: what is open around somebody hidden (across, up, how wide, how far); people: {limbs or art (a picture of sprite.mjs), x,y,z, yaw, hero}. Four numbers a character: letter and colour, ground, how far, who
export function draw({cols,rows,cam,key,cw,mood,t,flick,turning,own,cuts,gap,people,patience=1e9}){const M=typeof mood==='number'?MOODS[mood]:mood,s=cw/4,q=now,a0=cam[0]*cw,a1=a0+cols*cw,b1=-cam[1]*2*cw,b0=b1-rows*2*cw;
  // the squares in the picture; the solids of those a little outside it (eight metres, or thirty characters) are kept ready as well
  matters();if(turned!==had){had=turned;stale=anew=true}
  const key2=[a0,a1,b0,b1,...R].join();if(key2!==looked){looked=key2;squares(R,U,a0,a1,b0,b1,want);waiting=-1}
  let same=!sun(M,a0,a1,b0,b1)&&!anew;anew=false;if(same)for(let t=0;t<seen.length;t++)if(want[t]&&seen[t]!==1){same=false;break}if(!same){const m=Math.max(8,cw*30);squares(R,U,a0-m,a1+m,b0-m,b1+m,seen);gather(seen)}
  if(waiting&&cw<.6){beside(want,ring);const sq=v=>Math.max(0,Math.min(NT-1,Math.floor((v+B)/TILE)));for(const l of wide){const a=dot(R,...l.p),b=dot(U,...l.p);if(a>a0-l.r&&a<a1+l.r&&b>b0-l.r&&b<b1+l.r)for(let z=sq(l.p[2]-l.r);z<=sq(l.p[2]+l.r);z++)for(let x=sq(l.p[0]-l.r);x<=sq(l.p[0]+l.r);x++)ring[z*NT+x]=1}carveSeen(ring,patience,(a0+a1)/2,(b0+b1)/2)}
  // (solids that came only now may have needed more room than there was: then what is drawn is put in order once more)
  if(anew){anew=false;gather(seen)}
  if(out.length<cols*rows*4)out=new Uint32Array(cols*rows*4)
  q.u.set([cols,rows,lights.length,glyphs]);q.i.set(key,4);q.f.set([cw,t,...M.sun,M.fire,...M.col,M.glow,...M.amb,flick,...M.tint,turning,...sr,SR,...su,SN,...sd,FAR,B],6);q.u.set([VN,NT,0,SIZE[0],SIZE[1],names.length,idOf('cap')],37);q.f[39]=Y0;q.u.set(parts,46);q.f[44]=ca;q.f[45]=cb
  // one that is drawn: where its picture lies on the screen, to half a character down, and its shadow
  const picture=(p,n)=>{const a=p.art,px=a.px,o=n*16,x=dot(R,p.x,p.y,p.z)/cw-cam[0],y=-dot(U,p.x,p.y,p.z)/(2*cw)-cam[1],X=Math.round(x),y2=p.hero?Math.round(y)*2:Math.round(y*2),Y=Math.floor(y2/2),half=(y2-Y*2)/2,box=(u0,u1,v0,v1)=>{const x0=Math.max(0,X+Math.floor(u0/cw)-1),x1=Math.min(cols,X+Math.ceil(u1/cw)+1),y0=Math.max(0,Y+Math.floor(-v1/(2*cw))-1),y1=Math.min(rows,Y+Math.ceil(-v0/(2*cw)+half)+1);return[x0,y0,Math.max(0,x1-x0),Math.max(0,y1-y0)]}
    const u0=-a.ax*px,u1=(a.w-a.ax)*px,v0=(a.ay-a.h)*px,v1=a.ay*px,Q=M.sun,f=Math.max(.05,Math.hypot(Q[0],Q[2])),len=Math.min(5,v1/.866*f/Math.max(.05,Q[1])),w=Math.max(-u0,u1),sx=-Q[0]/f*len,sz=-Q[2]/f*len,sa=R[0]*sx+R[2]*sz,sb=U[0]*sx+U[2]*sz,shade=box(Math.min(0,sa)-w,Math.max(0,sa)+w,Math.min(0,sb)-w*.5-.1,Math.max(0,sb)+w*.5+.1),body=box(u0,u1,v0,v1)
    figs.f.set([p.x,p.y,p.z,px,half],o);figs.u.set([a.at,a.w|a.h<<16,((p.hero?1:0)|a.ax<<1|a.ay<<16)>>>0],o+5);figs.i.set([...shade,X,Y,body[0],body[1]],o+8);sizes.set([-shade[2],shade[3],-body[2],body[3]],n*4);p.X=X;p.Y=Y}
  let n=0,k=0;const total=people.reduce((a,p)=>a+(p.limbs?.length||0),0);for(const[a,l]of news())G.patch(SHEET,sheet.subarray(a,a+l),a*4);if(limbs.f.length<total*32)limbs=table(total*2,32);if(figs.f.length<people.length*16){figs=table(people.length*2,16);sizes=new Int32Array(people.length*8)}
  for(const p of people){if(p.art){picture(p,n++);continue}const L=p.limbs,c=Math.cos(p.yaw),z=Math.sin(p.yaw),rot=v=>[v[0]*c-v[2]*z,v[1],v[0]*z+v[2]*c],r=rot(R),u=rot(U),Q=rot(M.sun),[x,y]=[dot(R,p.x,p.y,p.z)/cw-cam[0],-dot(U,p.x,p.y,p.z)/(2*cw)-cam[1]],X=Math.round(x),Y=Math.round(y);let a0=1e9,a1=-1e9,b0=1e9,b1=-1e9,top=0;const o=n*16
    figs.f.set([p.x,p.y,p.z,c,z],o);let far=0;for(const l of L)far=Math.max(far,Math.hypot(...l.c)+l.R);figs.u.set([k,L.length,((p.hero?1:0)|Math.ceil(far*4)<<1|(p.solid?1<<31:0))>>>0],o+5);for(const l of L){const a=dot(r,...l.c),b=dot(u,...l.c);a0=Math.min(a0,a-l.R);a1=Math.max(a1,a+l.R);b0=Math.min(b0,b-l.R);b1=Math.max(b1,b+l.R);top=Math.max(top,l.c[1]+l.R*.6);const i=k++*32,f=limbs.f;f.set(l.a,i);f[i+3]=l.h;f.set(l.x,i+4);f[i+7]=l.ra;f.set(l.y,i+8);f[i+11]=l.rb;f.set(l.z,i+12);f[i+15]=l.B;f.set(l.c,i+16);f[i+19]=l.R;f[i+20]=l.A;f[i+21]=l.sx;f[i+22]=l.sz;f[i+23]=l.s;f[i+24]=l.k;limbs.u[i+25]=l.m;limbs.u[i+26]=l.g;f[i+27]=l.n;f[i+28]=l.fold;f[i+29]=l.ph;f[i+30]=l.form||0;f[i+31]=l.deck||0}
    const box=(a,b,c,d)=>{const x0=Math.max(0,X+Math.floor(a/cw)-1),x1=Math.min(cols,X+Math.ceil(b/cw)+1),y0=Math.max(0,Y+Math.floor(-d/(2*cw))-1),y1=Math.min(rows,Y+Math.ceil(-c/(2*cw))+1);return[x0,y0,Math.max(0,x1-x0),Math.max(0,y1-y0)]},len=Math.min(5,top/Q[1]),sx=-Q[0]*len,sz=-Q[2]*len,sa=r[0]*sx+r[2]*sz,sb=u[0]*sx+u[2]*sz,body=box(a0,a1,b0,b1),cast=box(Math.min(a0,a0+sa),Math.max(a1,a1+sa),Math.min(b0,b0+sb),Math.max(b1,b1+sb))
    figs.i.set([...cast,X,Y,body[0],body[1]],o+8);sizes.set([cast[2],cast[3],body[2],body[3]],n*4);p.X=X;p.Y=Y;n++}
  if(n){if(k)G.put(LIMB,limbs.f.subarray(0,k*32),128);G.put(FIGURE,figs.f.subarray(0,n*16),64)}if(cuts)G.put(CUT,cuts,4)
  arrange(V);set(R,U,V,s,cam[0]*cw,-cam[1]*2*cw,cols*4,rows*8,cuts?own:-1,gap);G.draw(view.f,now.f,cols,rows,hard+melted,n,sizes,out);return out}
