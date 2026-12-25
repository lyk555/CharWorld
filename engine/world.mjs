// The world that is being shown: its data, the ground of its map, and what must be opened to look into a room.
import {load} from './file.mjs'
import {widen} from './view.mjs'
import {land,spread,bricks,heightAt} from './melt.mjs'
import {hash,noise,within,prims,lights,flames,halls,items,rooms,marks,MT} from './solid.mjs'
export const D=load(process.env.CHARWORLD)
const over=D.land?.q?64/D.land.q/4:2 // the squares of the land end where this one ends
export const B=Math.max(40,Math.ceil((Math.ceil(Math.max(...D.size)/2)+8)/over)*over) // half the side of the square that is computed
const patches=D.land?spread(D.land,B):[];const at=new Map(),good=(D.items||[]).filter(i=>i.t==='good');for(const i of good)at.set(i.a,0).set(i.b,0);D.prims.forEach((p,i)=>{if(at.has(i))at.set(i,prims.length);if(p.k===3)for(const q of bricks(p,land.low))prims.push(q);else prims.push(p)});if(at.has(D.prims.length))at.set(D.prims.length,prims.length);for(const p of patches)prims.push(p)
const all=(to,L)=>{for(const v of L)to.push(v)}
all(lights,D.lights);all(flames,D.flames);all(halls,D.halls);all(items,D.items);all(rooms,D.rooms);all(marks,D.marks);Object.assign(MT,D.MT);prims.forEach((p,i)=>{p.id=i;if(p.pl)p.pl=Float64Array.from(p.pl)})
// what can be taken up, each by a name that is the same as long as it is put in the same place
{const had={};for(const i of good){i.a=at.get(i.a);i.b=at.get(i.b);const n=i.kind+'@'+i.p.map(v=>v.toFixed(2)).join('_');had[n]=(had[n]||0)+1;i.id=had[n]>1?n+'~'+had[n]:n}}
export const people=D.people,title=D.title
// ---- which solids stand where: squares of sixteen metres, each with the solids that reach into it. Whoever draws, walks or lights asks only the squares they need
export const TILE=16,NT=Math.ceil(B*2/TILE),first=new Uint32Array(NT*NT+1),low=new Float32Array(NT*NT).fill(1e9),high=new Float32Array(NT*NT).fill(-1e9),edge=[-B,-B,B,B]
const tileOf=v=>{const t=Math.floor((v+B)/TILE);return t<0?0:t>=NT?NT-1:t};let tall=0,deep=0
for(const p of prims){const b=p.bb,x1=tileOf(b[3]),z1=tileOf(b[5]);edge[0]=Math.min(edge[0],b[0]);edge[1]=Math.min(edge[1],b[2]);edge[2]=Math.max(edge[2],b[3]);edge[3]=Math.max(edge[3],b[5]);tall=Math.max(tall,b[4]);deep=Math.min(deep,b[1]);for(let z=tileOf(b[2]);z<=z1;z++)for(let x=tileOf(b[0]);x<=x1;x++){const t=z*NT+x;first[t+1]++;if(b[1]<low[t])low[t]=b[1];if(b[4]>high[t])high[t]=b[4]}}
for(let t=0;t<NT*NT;t++)first[t+1]+=first[t]
export const inTile=new Uint32Array(first[NT*NT]);{const n=first.slice();for(const p of prims){const b=p.bb,x1=tileOf(b[3]),z1=tileOf(b[5]);for(let z=tileOf(b[2]);z<=z1;z++)for(let x=tileOf(b[0]);x<=x1;x++)inTile[n[z*NT+x]++]=p.id}}
export const TOP=tall;widen(B<=136&&tall<=60&&deep>=-50?170:B*1.42+Math.max(tall,-deep)+10)
// the solids whose boxes reach into a stretch of ground, in their own order
const mark=new Uint32Array(prims.length);let round=0;export function around(x0,z0,x1,z1){const L=[];round++;for(let z=tileOf(z0);z<=tileOf(z1);z++)for(let x=tileOf(x0);x<=tileOf(x1);x++)for(let t=z*NT+x,k=first[t];k<first[t+1];k++){const i=inTile[k];if(mark[i]===round)continue;mark[i]=round;const b=prims[i].bb;if(b[0]<=x1&&b[3]>=x0&&b[2]<=z1&&b[5]>=z0)L.push(i)}return L.sort((a,b)=>a-b)}
// ---- the ground: every letter of the map that is not a ground takes the ground beside it
const LIKE={grass:[',',[.17,.40,.32]],paving:[':',[.36,.37,.395]],earth:['.',[.33,.30,.29]],water:['~',[.04,.10,.14]],sand:['.',[.50,.44,.32]],snow:['.',[.62,.66,.72]],boards:['=',[.40,.29,.2]]}
export const GR={',':{k:',',c:LIKE.grass[1]},':':{k:':',c:LIKE.paving[1]},'.':{k:'.',c:LIKE.earth[1]},'~':{k:'~',c:LIKE.water[1]}};for(const c in D.grounds){const g=D.grounds[c],l=LIKE[g.like]||LIKE.earth;GR[c]={k:l[0],c:g.color||l[1]}}
const rows=D.rows,R=rows.length,C=rows[0].length,kinds=rows.map((l,r)=>[...l].map((ch,c)=>{if(GR[ch])return ch;for(let d=1;d<9;d++)for(const[a,b]of[[d,0],[-d,0],[0,1],[0,-1]]){const q=rows[r+b*Math.ceil(d/3)]?.[c+a];if(q&&GR[q])return q}return','}))
export const KINDS=kinds.flat(),SIZE=[R,C]
export const groundAt=(x,z)=>{const j=(noise(x*.35,z*.35)-.5)*3.2,c=Math.round(x/2+(C-1)/2+j*.5),r=Math.round(z/4+(R-1)/2+j*.25);return KINDS[(r<0?0:r>=R?R-1:r)*C+(c<0?0:c>=C?C-1:c)]}
export const kindAt=(x,z)=>GR[groundAt(x,z)].k
// ---- a storey one looks into: what hangs over it is taken away, what stands before it is cut at the height of the chest
export const views=[];rooms.forEach((r,i)=>{let v=views.find(v=>v.g===r.g&&Math.abs(v.y-r.y)<.7);if(!v)views.push(v={g:r.g,y:r.y,rooms:[],top:r.y+r.h});v.rooms.push(r);v.top=Math.max(v.top,r.y+r.h);r.v=views.indexOf(v)})
const local=(r,x,z)=>{const a=x-r.x,b=z-r.z;return[a*r.C-b*r.S,a*r.S+b*r.C]},inRoom=(r,x,z,e)=>{const[u,v]=local(r,x,z);return Math.abs(u)<r.hw+e&&Math.abs(v)<r.hd+e}
export const roomAt=(x,y,z)=>rooms.find(r=>y>r.y-.5&&y<r.y+Math.max(1.8,r.h-.4)&&inRoom(r,x,z,.12))
// for one storey: the solids that may be in the way from any side, each with the points of it that stand higher than a chest
function near(v){const L=[];for(const p of prims){const b=p.bb;if(b[4]<=v.y+1.25)continue;if(p.g===v.g&&b[1]>=(p.k===3?v.top-.2:v.y+1.7)&&(p.m!=='lamp'||b[1]>v.top)){L.push({p,gone:true});continue}
    if(!v.rooms.some(r=>Math.hypot((b[0]+b[3])/2-r.x,(b[2]+b[5])/2-r.z)<Math.hypot(b[3]-b[0],b[5]-b[2])/2+Math.hypot(r.hw,r.hd)+(b[4]-v.y)*1.75))continue
    const M=p.M,l=p.lb,n=k=>Math.max(1,Math.min(6,Math.ceil((l[k+3]-l[k])/.4))),[a,c,d]=[n(0),n(1),n(2)],P=[];for(let i=0;i<=a;i++)for(let j=0;j<=d;j++)for(let k=0;k<=c;k++){const x=l[0]+(l[3]-l[0])*i/a,y=l[1]+(l[4]-l[1])*k/c,z=l[2]+(l[5]-l[2])*j/d;if((p.k===1||p.k===2)&&Math.hypot(x,z)>Math.max(l[3],.1)*1.02)continue;const h=p.oy+M[1]*x+M[4]*y+M[7]*z-v.y;if(h<1.3)continue;if(p.k>2&&!within(p,p.ox+M[0]*x+M[3]*y+M[6]*z,p.oy+M[1]*x+M[4]*y+M[7]*z-.01,p.oz+M[2]*x+M[5]*y+M[8]*z,.25))continue;P.push(p.ox+M[0]*x+M[3]*y+M[6]*z,h,p.oz+M[2]*x+M[5]*y+M[8]*z)}
    if(P.length)L.push({p,P,drop:p.k===2||p.tilt||p.leaf||p.k<3&&b[1]>v.y+.4})}return L}
// what is cut (1) and what is taken away (2) to look into it from the side kx,kz: how far the eye's ray goes over the ground for each metre it falls
export function cutsOf(vi,kx,kz,out){const v=views[vi];out.fill(0);v.near??=near(v);for(const{p,gone,P,drop}of v.near){if(gone){out[p.id]=2;continue}find:for(const r of v.rooms)for(let i=0;i<P.length;i+=3)if(inRoom(r,P[i]-kx*P[i+1],P[i+2]-kz*P[i+1],-.12)){out[p.id]=drop?2:1;break find}}return out}

// a light or a flame that belongs to a storey taken away
export const goneAt=(q,vi)=>{const v=views[vi];return!!v&&q.g===v.g&&q.p[1]>v.top}
