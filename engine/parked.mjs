// The cars that were only built: whatever a world's code puts down with a function called car, coupe, taxi, truck ... stands there as scenery until whoever plays
// comes up to it. Then the world of the residents is told of it (play.mjs: found), and from there on it is a vehicle like any other, looking just as it was built.
import {prims,halls,lights,rooms,MT} from './solid.mjs'
import {blocks,attend,fill,said} from './world.mjs'
import {begin,done,group,flat,drum,P,E,colour,neon} from './flesh.mjs'
const KIND={car:'car',coupe:'car',sedan:'car',taxi:'car',cab:'car',jeep:'car',roadster:'car',supercar:'car',hatchback:'car',truck:'truck',lorry:'truck',van:'truck',pickup:'truck',bus:'bus',motorbike:'motorbike',motorcycle:'motorbike',scooter:'motorbike',moped:'motorbike',bicycle:'bicycle',bike:'bicycle'}
// how long and how wide such a thing can be: a garage called carShed is none
const SIZE={car:[2.4,7,1,3.4],truck:[3.2,13,1.4,4.2],bus:[5,16,1.6,4.2],motorbike:[1.2,3.4,.2,1.7],bicycle:[1.1,2.6,.1,1.1]}
// its name: what it is called and where it stands, in the metres of its own region
const nameOf=h=>{const[x,z]=h.own||[h.x,h.z];return`${h.r?h.r+'/':''}${h.fn}@${x.toFixed(2)}_${z.toFixed(2)}`}
const kindOf=fn=>KIND[fn.toLowerCase()]||KIND[fn.replace(/\d+$/,'').split(/(?=[A-Z])|_/).at(-1).toLowerCase()]
// parked: those whose block has been read once; carOf: one by its name, wherever it is; carsIn: those of a block. raw: its solids as they were built; ids: where they are now
export const parked=new Map();const cars=new Map(),named=new Map(),inside=new Set(rooms.map(r=>r.g));halls.forEach((h,i)=>{const k=h.fn&&kindOf(h.fn);if(!k||inside.has(i+1))return;const q={kind:k,h,g:i+1,raw:[],ids:[],lamps:[]},id=nameOf(h);cars.set(i+1,q);named.has(id)?named.get(id).push(q):named.set(id,[q])});if(cars.size)lights.forEach((l,i)=>cars.get(l.g)?.lamps.push(i))
const lots=new Map();for(const b of blocks)for(const g of b.halls||[])if(cars.has(g)){const q=cars.get(g);q.b=b;lots.has(b)?lots.get(b).push(q):lots.set(b,[q])}
const NO=[];export const carsIn=b=>lots.get(b)||NO,carOf=id=>{const q=parked.get(id);if(q||!named.has(id))return q;for(const c of named.get(id))if(c.b)fill(c.b);return parked.get(id)}
attend({come:part=>{const L=lots.get(part.b);if(!L)return;for(let i=part.a;i<part.a+part.n;i++)cars.get(prims[i].g)?.ids.push(i);if(L.some(q=>!q.done)){const[at,P]=said(part);P.forEach((p,j)=>{const q=cars.get(p.g);if(q&&!q.done)q.raw.push([at[j],p])})}if(part.k===part.b.lines.length-1)for(const q of L)if(!q.done)built(q)},go:part=>{for(const q of carsIn(part.b)){q.ids=[];if(!q.done)q.raw=[]}}})
function built(q){q.done=true;q.raw=q.raw.sort((a,b)=>a[0]-b[0]).map(r=>r[1]);const{h,raw}=q,b=[1e9,1e9,1e9,-1e9,-1e9,-1e9];for(const p of raw)for(let i=0;i<8;i++){const l=p.lb,v=local(h,p,[l[i&1?3:0],l[i&2?4:1],l[i&4?5:2]]);for(let k=0;k<3;k++){b[k]=Math.min(b[k],v[k]);b[k+3]=Math.max(b[k+3],v[k])}}
  const s=SIZE[q.kind],long=b[5]-b[2],wide=b[3]-b[0];if(!(long>=s[0]&&long<=s[1]&&wide>=s[2]&&wide<=s[3])){q.raw=[];return}
  Object.assign(q,{id:nameOf(h),x:h.x,y:h.y,z:h.z,yaw:Math.atan2(h.S,h.C),long:+long.toFixed(2),wide:+wide.toFixed(2),high:+b[4].toFixed(2)});if(!parked.has(q.id))parked.set(q.id,q)}
function turn(h,x,y,z){return[x*h.C-z*h.S,y,x*h.S+z*h.C]}
function local(h,p,[x,y,z]){const M=p.M;return turn(h,p.ox+M[0]*x+M[3]*y+M[6]*z-h.x,p.oy+M[1]*x+M[4]*y+M[7]*z-h.y,p.oz+M[2]*x+M[5]*y+M[8]*z-h.z)}
// ---- drawn as it was built, by limbs
const matter=(m,c)=>{const t=MT[m];return t?.glow?neon(t.color||[1,.9,.7],t.glow):c?colour(c):t?.color?colour(t.color):'steel'}
// flat sides, each a plane: from where to where up, and how far to each side below and above
function sides(pl){const n=pl.length/4,at=i=>[pl[i*4],pl[i*4+1],pl[i*4+2],pl[i*4+3]];let y0=0,y1=1;for(let i=0;i<n;i++){const[,b,,c]=at(i);if(b>.9)y1=c/b;else if(b<-.9)y0=c/b}
  const far=(k,s,y)=>{let r=1e9;for(let i=0;i<n;i++){const q=at(i);if(q[k]*s>.2&&Math.abs(q[2-k])<.2)r=Math.min(r,(q[3]-q[1]*y)/q[k]*s)}return r},ends=y=>({x:[-far(0,-1,y),far(0,1,y)],z:[-far(2,-1,y),far(2,1,y)]});return{y0,y1,a:ends(y0),b:ends(y1)}}
function piece(at,way,t,q,m){if(!(t===0||t===1||t===2||t===3))return
  if(t===0){const s=sides(q.pl),wide=e=>e[1]-e[0],mid=e=>(e[0]+e[1])/2,ax=wide(s.a.x),bx=wide(s.b.x),az=wide(s.a.z),bz=wide(s.b.z);if(![ax,bx,az,bz].every(v=>v<99&&v>-1e-6))return
    // it can lean in toward its top on two sides: those that lean the most
    const long=1-bz/az>1-bx/ax,l=long?az:ax,u=long?bz:bx,half=(long?(ax+bx):(az+bz))/4,cx=(mid(s.a.x)+mid(s.b.x))/2,cz=(mid(s.a.z)+mid(s.b.z))/2;if(l<=0||half<=0)return;group();const f=flat(at(cx,s.y0,cz),at(cx,s.y1,cz),l/2,half,m,{face:long?way(1,0,0):way(0,0,1)});f.deck=Math.max(0,Math.min(.96,1-u/l));return}
  group();if(t===1){const r0=q.r0,r1=q.r1,h=q.h;if(Math.abs(r0-r1)<.03)drum(at(0,0,0),at(0,h,0),0,(r0+r1)/2,m);else for(let i=0;i<3;i++)drum(at(0,h*i/3,0),at(0,h*(i+1)/3,0),0,r0+(r1-r0)*(i+.5)/3,m)}
  else if(t===2)E(at(0,0,0),q.rx,q.ry,q.rz,m);else P(at(0,0,0),at(0,q.h,0),q.r0,q.r1,m)}
export function drawn(q){begin();const h=q.h;for(const p of q.raw){const at=(x,y,z)=>local(h,p,[x,y,z]),way=(x,y,z)=>{const M=p.M;return turn(h,M[0]*x+M[3]*y+M[6]*z,M[1]*x+M[4]*y+M[7]*z,M[2]*x+M[5]*y+M[8]*z)}
    if(p.k<3)piece(at,way,p.k,p,matter(p.m,p.c));else if(p.k===5)piece(at,way,3,p,matter(p.m,p.c))
    else if(p.k===3)for(const b of p.bits){if(b.cut)continue;const M=b.M,to=(x,y,z)=>[b.o[0]+M[0]*x+M[3]*y+M[6]*z,b.o[1]+M[1]*x+M[4]*y+M[7]*z,b.o[2]+M[2]*x+M[5]*y+M[8]*z];piece((x,y,z)=>at(...to(x,y,z)),(x,y,z)=>way(M[0]*x+M[3]*y+M[6]*z,M[1]*x+M[4]*y+M[7]*z,M[2]*x+M[5]*y+M[8]*z),b.t,b.t===2?{rx:b.r0,ry:b.h,rz:b.r1}:b,matter(b.m||p.m,b.c||p.c))}}
  return done()}
