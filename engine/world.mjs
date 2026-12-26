// The world that is being shown: its data, what stands there (read block by block as it is wanted, and let go again), the ground of its map, and what must be opened to look into a room.
import fs from 'fs'
import os from 'os'
import path from 'path'
import {open,head} from './file.mjs'
import {regionsOf,builtOf} from './border.mjs'
import {solidsOf,SIDE,CELL} from './blocks.mjs'
import {Pool} from './pool.mjs'
import {widen} from './view.mjs'
import {land,spread,bricks,heightAt} from './melt.mjs'
import {hash,noise,within,prims,lights,flames,halls,items,rooms,marks,MT} from './solid.mjs'
const W=open(process.env.CHARWORLD);export const D=W.head
// the regions, the first first: each its rectangle, where its middle lies and where one begins there
export const PARTS=(D.regions||[{id:'',at:[0,0],size:D.size,title:D.title}]).map(({id,at,size,title,start})=>({id,at,title,start,x0:at[0]-size[0]/2,z0:at[1]-size[1]/2,x1:at[0]+size[0]/2,z1:at[1]+size[1]/2}))
export const partAt=(x,z)=>{let b=PARTS[0],e=1e9;if(PARTS.length>1)for(const q of PARTS){const d=Math.max(0,q.x0-x,x-q.x1,q.z0-z,z-q.z1);if(d<e){e=d;b=q}}return b}
// how far they reach together. (The map reaches as far on the other side, for its middle is that of the first)
export const SPAN=D.span||[-D.size[0]/2,-D.size[1]/2,D.size[0]/2,D.size[1]/2]
// every region has its own residents, and what they tell of has its region before its name here: e1/anna. whose: which region that is; bare: the name alone, as its own town knows it
export const whose=D.regions?id=>{const i=id?id.indexOf('/'):-1;return i>0?id.slice(0,i):''}:()=>'',bare=id=>{const t=whose(id);return t?id.slice(t.length+1):id}
const over=D.land?.q?64/D.land.q/4:2 // the squares of the land end where this one ends
const half=(size,over)=>Math.max(40,Math.ceil((Math.ceil(Math.max(...size)/2)+8)/over)*over)
export const B=half(D.size,over) // half the side of the square that is computed
export const hills=D.land?spread(D.land,B):null;const all=(to,L)=>{for(const v of L)to.push(v)}
all(lights,W.index.lights);all(flames,W.index.flames);all(halls,W.index.halls);all(items,W.index.items);all(rooms,W.index.rooms);all(marks,W.index.marks);Object.assign(MT,D.MT)
// what can be taken up, each by a name that is the same as long as it is put in the same place. a, b: its solids, as long as they are at hand
{const had={};for(const i of items)if(i.t==='good'){i.a=i.b=0;const r=D.blocks[i.at[0]]?.r,n=(r?D.regions[r].id+'/':'')+i.kind+'@'+(i.own?[i.own[0],i.p[1],i.own[1]]:i.p).map(v=>v.toFixed(2)).join('_');had[n]=(had[n]||0)+1;i.id=had[n]>1?n+'~'+had[n]:n}}
export const people=D.people,title=D.title
// ---- what stands there. Halls, rooms, lamps and things are few and always known; the solids are many, and only those are here that somebody looks at, walks among or asks for
// (need; engine/near.mjs). prims is a room with places: a block that is read takes some, a line of it at a time; one that is let go leaves NONE in them, which is nowhere and like nothing
// blocks: {i, box, cells: the boxes of their squares of sixteen metres, one behind the other, lines, have: how many of its lines are here, parts: what each of them took: {b, k: which line, a: from which place, n: how many}, …}; the land has blocks of its own, made instead of read
export const TILE=16,NT=Math.ceil(B*2/TILE),blocks=[],NONE=Object.freeze({k:0,g:0,n:0,m:'stone',m2:null,holes:null,soft:true,leaf:1,floor:false,tilt:0,ox:0,oy:0,oz:0,M:[1,0,0,0,1,0,0,0,1],lb:[0,0,0,0,0,0],bb:[1e9,1e9,1e9,-1e9,-1e9,-1e9],pl:new Float64Array(24)})
const boxesOf=(c,[X,Z])=>{const L=new Float32Array(c.length/4*6);for(let i=0,o=0;i<c.length;i+=4,o+=6)L.set([c[i]*CELL+X,c[i+2],c[i+1]*CELL+Z,(c[i]+1)*CELL+X,c[i+3],(c[i+1]+1)*CELL+Z],o);return L}
let count=0;{const L=D.blocks.map((b,i)=>({...b,cells:boxesOf(b.cells,b.r?D.regions[b.r].at:[0,0]),i,have:0,parts:[],goods:[],starts:[],used:0}));for(const i of items)if(i.t==='good'&&i.at[3])L[i.at[0]].goods.push(i);all(blocks,L)
  // what number each solid has in the whole, where every brick counts as one: from which number on each stretch of a block's solids goes
  const from=L.map(()=>0),more=L.map(()=>0);for(let i=0;i<D.runs.length;i+=2){const b=L[D.runs[i]],n=D.runs[i+1],a=from[b.i],e=a+n;b.starts.push(a,count);count+=n;let k=more[b.i];for(;b.more[k]<e;k+=2)count+=b.more[k+1];more[b.i]=k;from[b.i]=e}
  if(hills){const{E,N,has,boxOf}=hills,by=new Map();for(let j=0,t=0;j<N;j++)for(let i=0;i<N;i++,t++)if(has(t)){const x=i*E-B,z=j*E-B,[lo,hi]=boxOf(t),k=Math.floor(x/SIDE)+','+Math.floor(z/SIDE);let b=by.get(k);if(!b){by.set(k,b={i:blocks.length,land:[],low:new Map(),box:[1e9,1e9,1e9,-1e9,-1e9,-1e9],have:0,parts:[],goods:[],used:0});blocks.push(b)}b.land.push(x,z,count++);{const i=Math.floor(x/CELL),j=Math.floor(z/CELL),k=i+','+j,c=b.low.get(k);if(!c)b.low.set(k,[i,j,lo,hi]);else{c[2]=Math.min(c[2],lo);c[3]=Math.max(c[3],hi)}}const q=b.box;q[0]=Math.min(q[0],x);q[1]=Math.min(q[1],lo);q[2]=Math.min(q[2],z);q[3]=Math.max(q[3],x+E);q[4]=Math.max(q[4],hi);q[5]=Math.max(q[5],z+E)}for(const b of by.values()){b.lines=[[0,b.land.length/3,4096]];b.cells=boxesOf([...b.low.values()].flat(),[0,0]);b.low=null}}}
export const solids=count
// which blocks reach into each square of sixteen metres, and how many of them are not whole yet; how far everything reaches past the map
export const edge=[-B,-B,B,B];const tileOf=v=>{const t=Math.floor((v+B)/TILE);return t<0?0:t>=NT?NT-1:t};let tall=0,deep=0
const by=new Map(),lack=new Uint16Array(NT*NT),NOBODY=[],tilesOf=(b,f)=>{for(const t of b.tiles)f(t)}
for(const b of blocks){const q=b.box;if(!q)continue;edge[0]=Math.min(edge[0],q[0]);edge[1]=Math.min(edge[1],q[2]);edge[2]=Math.max(edge[2],q[3]);edge[3]=Math.max(edge[3],q[5]);tall=Math.max(tall,q[4]);deep=Math.min(deep,q[1]);const T=new Set(),c=b.cells;for(let o=0;o<c.length;o+=6)for(let z=tileOf(c[o+2]),e=tileOf(c[o+5]);z<=e;z++)for(let x=tileOf(c[o]),e=tileOf(c[o+3]);x<=e;x++)T.add(z*NT+x);b.tiles=[...T];tilesOf(b,t=>{let L=by.get(t);if(!L)by.set(t,L=[]);L.push(b);lack[t]++})}
const farOf=(B,tall,deep)=>B<=136&&tall<=60&&deep>=-50?170:B*1.42+Math.max(tall,-deep)+10;const deepest=deep;export const TOP=tall;widen(farOf(B,tall,deep))
// how much farther out the eye's plane lies than it did when there was only the first region: what is drawn by how far off something is stays as it was when the world grows (engine/eye.mjs)
export const GREW=D.regions?(()=>{let tall=0,deep=0;for(const b of blocks)if(b.box&&(b.land?partAt((b.box[0]+b.box[3])/2,(b.box[2]+b.box[5])/2).id==='':!b.r)){tall=Math.max(tall,b.box[4]);deep=Math.min(deep,b.box[1])}return farOf(B,TOP,deepest)-farOf(half(D.regions[0].size,D.land?.list[0].flat?2:over),tall,deep)})():0
export const whole=t=>!lack[t],blocksAt=t=>by.get(t)||NOBODY,squaresOf=b=>b.tiles||NOBODY
// which solids stand where: squares of sixteen metres, each with the solids that reach into it. Whoever draws, walks or lights asks only the squares they need
const cells=Array(NT*NT);export const low=new Float32Array(NT*NT).fill(1e9),high=new Float32Array(NT*NT).fill(-1e9),inTile=t=>cells[t]||NOBODY
// no: which solid of the whole world is in a place. Where the order counts (which of two faces in one plane is seen; what the residents are told) it is this one
export let no=new Uint32Array(0);let mark=new Uint32Array(0)
// who keeps something for each place says so: come(part) and go(part) when solids come and go, grown(how many places there are)
const LOOK=[];export function attend(o){LOOK.push(o);o.grown?.(prims.length);for(const b of blocks)for(const p of b.parts)o.come?.(p)}
const wider=n=>{for(let i=prims.length;i<n;i++)prims.push(NONE);const a=new Uint32Array(n);a.set(no);no=a;mark=new Uint32Array(n);for(const o of LOOK)o.grown?.(n)}
export const places=new Pool(4096,wider);wider(4096)
// how many solids may be here at once: a sixty-fourth of the computer's memory, at some 2.4 KB each, and on a small computer still enough for a whole town. A world that is not larger is all here after a while; of a larger one what is near, and where one has just been
export const ROOM=+process.env.CHARWORLD_ROOM||Math.max(1e5,Math.round(os.totalmem()/64/2400))
// goes up when what is seen has changed: solids came into the picture (stir). left: when places were left, where others may stand soon
export let turned=0;export const stir=()=>{turned++};let left=0
const numbers=b=>{const L=new Uint32Array(b.n),S=b.starts;for(let r=0,m=0;r<S.length;r+=2){let n=S[r+1];for(let i=S[r],e=S[r+2]??b.n;i<e;i++){L[i]=n++;if(b.more[m]===i){n+=b.more[m+1];m+=2}}}return L}
// the bytes of a line; all as far as line `to` are read with it. They may have been read before (b.kept: [from which byte, the bytes])
const until=(b,k)=>{let a=0;for(let i=0;i<k;i++)a+=b.lines[i][0];return a},down=b=>b.r?D.regions[b.r].low:D.low
function text(b,k,to){const a=until(b,k),e=a+b.lines[k][0];if(!(b.kept&&b.kept[0]<=a&&b.kept[0]+b.kept[1].length>=e))b.kept=[a,W.read(b.i,a,until(b,Math.max(k+1,to)))];return b.kept[1].toString('utf8',a-b.kept[0],e-b.kept[0])}
// what a line says, for whoever comes too late for it: [which solids of the block, those solids as they were built]
export const said=({b,k,raw})=>raw||(b.land?[[],[]]:solidsOf(D,b,W.read(b.i,until(b,k),until(b,k+1)).toString('utf8')))
// one more line of a block
export function more(b,to=b.lines.length){const k=b.have,L=[],N=[],first=[];let raw=null
  if(b.land)for(let i=0;i<b.land.length;i+=3){L.push(hills.patch(b.land[i],b.land[i+1]));N.push(b.land[i+2])}
  else{raw=solidsOf(D,b,text(b,k,to));const num=b.num??=numbers(b),lo=down(b);raw[1].forEach((p,j)=>{first.push(L.length);let n=num[raw[0][j]];if(p.k===3)for(const q of bricks(p,lo)){L.push(q);N.push(n++)}else{if(p.pl)p.pl=Float64Array.from(p.pl);L.push(p);N.push(n)}});first.push(L.length)}
  const n=L.length,a=places.take(n),part={b,k,a,n,raw};for(let j=0;j<n;j++){const p=L[j],i=a+j,q=p.bb;p.id=i;prims[i]=p;no[i]=N[j];const x1=tileOf(q[3]),z1=tileOf(q[5]);for(let z=tileOf(q[2]);z<=z1;z++)for(let x=tileOf(q[0]);x<=x1;x++){const t=z*NT+x;(cells[t]??=[]).push(i);if(q[1]<low[t])low[t]=q[1];if(q[4]>high[t])high[t]=q[4]}}
  for(const i of b.goods)if(i.at[1]===k){i.a=a+first[i.at[2]];i.b=a+first[i.at[2]+i.at[3]]}
  b.parts.push(part);b.have++;b.fresh=true;if(b.have===b.lines.length){b.kept=b.num=null;tilesOf(b,t=>{lack[t]--})}for(const o of LOOK)o.come?.(part);part.raw=null}
// a block is let go. Who lives there, what is burnt and what was carried off is not kept in it, and is not forgotten with it
export function drop(b){if(!b.have)return;if(b.have===b.lines.length)tilesOf(b,t=>{lack[t]++});for(const part of b.parts){for(const o of LOOK)o.go?.(part);for(let i=part.a;i<part.a+part.n;i++)prims[i]=NONE;places.give(part.a,part.n)}
  tilesOf(b,t=>{const L=cells[t]?.filter(i=>prims[i]!==NONE);cells[t]=L?.length?L:undefined;low[t]=1e9;high[t]=-1e9;for(const i of L||NOBODY){const q=prims[i].bb;if(q[1]<low[t])low[t]=q[1];if(q[4]>high[t])high[t]=q[4]}});for(const i of b.goods)i.a=i.b=0;b.parts=[];b.have=0;b.kept=b.num=null;left++}
// everything that reaches into a stretch of ground is here from now on; a block; the block of a thing
export const fill=b=>{while(b.have<b.lines.length)more(b)},bring=i=>fill(blocks[i.at[0]])
let asked=0;export function need(x0,z0,x1,z1){asked++;for(let z=tileOf(z0),e=tileOf(z1),f=tileOf(x1);z<=e;z++)for(let x=tileOf(x0);x<=f;x++)for(const b of blocksAt(z*NT+x)){b.used=asked;if(b.have===b.lines.length)continue;const q=b.box;if(q[0]<=x1&&q[3]>=x0&&q[2]<=z1&&q[5]>=z0)fill(b)}}
// read from the disk without waiting for it, and how many are under way
export let coming=0;export const ready=b=>!!(b.land||b.kept||!W.later);export function fetch_(b){if(b.asked||ready(b))return;b.asked=true;coming++;const a=until(b,b.have);W.later(b.i,a,b.bytes,r=>{coming--;b.asked=false;if(r&&b.have<b.lines.length&&!b.kept)b.kept=[a,r]})}
// when there is no more room, what was asked for the longest ago goes: for whoever asks and does not look (engine/ground.mjs)
export function rest(){if(places.used<=ROOM)return;for(const b of blocks.filter(b=>b.have).sort((a,b)=>a.used-b.used)){if(places.used<=ROOM*.8||b.used===asked)break;drop(b)}}
// the solids of a thing, wherever it was built: they are read for it alone when its block is not here
export function shapeOf(i){if(i.b>i.a)return prims.slice(i.a,i.b);if(i.shape)return i.shape;const[n,k,a,m]=i.at,b=blocks[n];return i.shape=m?said({b,k})[1].slice(a,a+m).flatMap(p=>p.k===3?bricks(p,down(b)):[p]):[]}
// the solids whose boxes reach into a stretch of ground, in the order of the world. there: only those that are here already
let round=0;export function around(x0,z0,x1,z1,there){if(!there)need(x0,z0,x1,z1);const L=[];round++;for(let z=tileOf(z0);z<=tileOf(z1);z++)for(let x=tileOf(x0);x<=tileOf(x1);x++)for(const i of inTile(z*NT+x)){if(mark[i]===round)continue;mark[i]=round;const b=prims[i].bb;if(b[0]<=x1&&b[3]>=x0&&b[2]<=z1&&b[5]>=z0)L.push(i)}return L.sort((a,b)=>no[a]-no[b])}
// ---- the ground: every letter of the map that is not a ground takes the ground beside it
const LIKE={grass:[',',[.17,.40,.32]],paving:[':',[.36,.37,.395]],earth:['.',[.33,.30,.29]],water:['~',[.04,.10,.14]],sand:['.',[.50,.44,.32]],snow:['.',[.62,.66,.72]],boards:['=',[.40,.29,.2]]}
export const GR={',':{k:',',c:LIKE.grass[1]},':':{k:':',c:LIKE.paving[1]},'.':{k:'.',c:LIKE.earth[1]},'~':{k:'~',c:LIKE.water[1]}};for(const c in D.grounds){const g=D.grounds[c],l=LIKE[g.like]||LIKE.earth;GR[c]={k:l[0],c:g.color||l[1]}}
// (but none beyond the border of its own region: a town keeps its ground, whatever comes to lie beside it)
const rows=D.rows,R=rows.length,C=rows[0].length,whereOf=(c,r)=>D.regions&&partAt((c-(C-1)/2)*2,(r-(R-1)/2)*4),kinds=rows.map((l,r)=>[...l].map((ch,c)=>{if(GR[ch])return ch;for(let d=1;d<9;d++)for(const[a,b]of[[d,0],[-d,0],[0,1],[0,-1]]){const q=rows[r+b*Math.ceil(d/3)]?.[c+a];if(q&&GR[q]&&whereOf(c,r)===whereOf(c+a,r+b*Math.ceil(d/3)))return q}return','}))
export const KINDS=kinds.flat(),SIZE=[R,C]
// the edges of the ground waver by the metres of the region they lie in, so that it is the same ground where the region is asked alone (ground.mjs). In its last eight metres before one that was there earlier it goes over into that one's:
// a road or a stream would jump there otherwise. FIRST: those that were there earlier, in this one's metres, and itself
const FIRST=D.regions?PARTS:(()=>{const d=path.dirname(path.resolve(process.env.CHARWORLD)),id=path.basename(d),home=path.resolve(d,'../..');if(path.basename(path.dirname(d))!=='regions')return PARTS;try{const L=regionsOf(home),i=L.findIndex(r=>r.id===id),[X,Z]=(L[i]||JSON.parse(fs.readFileSync(path.join(d,'plan.json'),'utf8'))).at;return[{at:[0,0],size:head(builtOf(home)).size},...i<0?L:L.slice(0,i)].map(({at:[x,z],size:[w,h]})=>({at:[x-X,z-Z],x0:x-X-w/2,z0:z-Z-h/2,x1:x-X+w/2,z1:z-Z+h/2})).concat(PARTS)}catch{return PARTS}})()
const waver=(x,z)=>{if(FIRST.length<2)return noise(x*.35,z*.35);let j=0,e=1e9;for(const q of FIRST){const d=Math.max(0,q.x0-x,x-q.x1,q.z0-z,z-q.z1);if(d<e){const k=Math.min(1,(e-d)/8);j+=(noise((x-q.at[0])*.35,(z-q.at[1])*.35)-j)*k*k*(3-2*k);e=d}}return j}
export const groundAt=(x,z)=>{const j=(waver(x,z)-.5)*3.2,c=Math.round(x/2+(C-1)/2+j*.5),r=Math.round(z/4+(R-1)/2+j*.25);return KINDS[(r<0?0:r>=R?R-1:r)*C+(c<0?0:c>=C?C-1:c)]}
export const kindAt=(x,z)=>GR[groundAt(x,z)].k
// ---- a storey one looks into: what hangs over it is taken away, what stands before it is cut at the height of the chest
export const views=[];rooms.forEach((r,i)=>{let v=views.find(v=>v.g===r.g&&Math.abs(v.y-r.y)<.7);if(!v)views.push(v={g:r.g,y:r.y,rooms:[],top:r.y+r.h});v.rooms.push(r);v.top=Math.max(v.top,r.y+r.h);r.v=views.indexOf(v)})
const local=(r,x,z)=>{const a=x-r.x,b=z-r.z;return[a*r.C-b*r.S,a*r.S+b*r.C]},inRoom=(r,x,z,e)=>{const[u,v]=local(r,x,z);return Math.abs(u)<r.hw+e&&Math.abs(v)<r.hd+e}
// the rooms by the square, each in all those from which it is no farther than fourteen metres: near enough to be named after it
const beside=new Map();for(const r of rooms){const e=14+Math.hypot(r.hw,r.hd);for(let z=tileOf(r.z-e),f=tileOf(r.z+e);z<=f;z++)for(let x=tileOf(r.x-e),g=tileOf(r.x+e);x<=g;x++){const t=z*NT+x,L=beside.get(t);if(L)L.push(r);else beside.set(t,[r])}}
export const roomsBy=(x,z)=>beside.get(tileOf(z)*NT+tileOf(x))||NOBODY
export const roomAt=(x,y,z)=>roomsBy(x,z).find(r=>y>r.y-.5&&y<r.y+Math.max(1.8,r.h-.4)&&inRoom(r,x,z,.12))
// for one storey: the solids that may be in the way from any side, each with the points of it that stand higher than a chest
// (a block too far off for its height has none)
function near(v){const L=[],over=(q,r)=>Math.hypot(Math.max(q[0]-r.x,r.x-q[3],0),Math.max(q[2]-r.z,r.z-q[5],0))<Math.hypot(q[3]-q[0],q[5]-q[2])/2+Math.hypot(r.hw,r.hd)+(q[4]-v.y)*1.75;for(const c of blocks)if(c.have&&v.rooms.some(r=>over(c.box,r)))for(const part of c.parts)for(let i=part.a;i<part.a+part.n;i++){const p=prims[i],b=p.bb;if(b[4]<=v.y+1.25)continue;if(p.g===v.g&&b[1]>=(p.k===3?v.top-.2:v.y+1.7)&&(p.m!=='lamp'||b[1]>v.top)){L.push({p,gone:true});continue}
    if(!v.rooms.some(r=>Math.hypot((b[0]+b[3])/2-r.x,(b[2]+b[5])/2-r.z)<Math.hypot(b[3]-b[0],b[5]-b[2])/2+Math.hypot(r.hw,r.hd)+(b[4]-v.y)*1.75))continue
    const M=p.M,l=p.lb,n=k=>Math.max(1,Math.min(6,Math.ceil((l[k+3]-l[k])/.4))),[a,c,d]=[n(0),n(1),n(2)],P=[];for(let i=0;i<=a;i++)for(let j=0;j<=d;j++)for(let k=0;k<=c;k++){const x=l[0]+(l[3]-l[0])*i/a,y=l[1]+(l[4]-l[1])*k/c,z=l[2]+(l[5]-l[2])*j/d;if((p.k===1||p.k===2)&&Math.hypot(x,z)>Math.max(l[3],.1)*1.02)continue;const h=p.oy+M[1]*x+M[4]*y+M[7]*z-v.y;if(h<1.3)continue;if(p.k>2&&!within(p,p.ox+M[0]*x+M[3]*y+M[6]*z,p.oy+M[1]*x+M[4]*y+M[7]*z-.01,p.oz+M[2]*x+M[5]*y+M[8]*z,.25))continue;P.push(p.ox+M[0]*x+M[3]*y+M[6]*z,h,p.oz+M[2]*x+M[5]*y+M[8]*z)}
    if(P.length)L.push({p,P,drop:p.k===2||p.tilt||p.leaf||p.k<3&&b[1]>v.y+.4})}return L}
// what is cut (1) and what is taken away (2) to look into it from the side kx,kz: how far the eye's ray goes over the ground for each metre it falls
export function cutsOf(vi,kx,kz,out){const v=views[vi];out.fill(0);for(const r of v.rooms){const e=Math.hypot(r.hw,r.hd);need(r.x-e,r.z-e,r.x+e,r.z+e)}if(v.of!==turned+left){v.of=turned+left;v.near=near(v)}for(const{p,gone,P,drop}of v.near){if(gone){out[p.id]=2;continue}find:for(const r of v.rooms)for(let i=0;i<P.length;i+=3)if(inRoom(r,P[i]-kx*P[i+1],P[i+2]-kz*P[i+1],-.12)){out[p.id]=drop?2:1;break find}}return out}

// a light or a flame that belongs to a storey taken away
export const goneAt=(q,vi)=>{const v=views[vi];return!!v&&q.g===v.g&&q.p[1]>v.top}
