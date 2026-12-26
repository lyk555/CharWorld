// Which blocks of the world are at hand (engine/world.mjs): what is in the picture and what throws its shadow into it at once, then what lies round it and where one is going,
// the farther the faster one goes and the wider one looks; the rest too when the whole world is not larger than there is room for. Of a larger one the farthest go when it is full.
import {R,U,LOW} from './view.mjs'
import {blocks,more,drop,fetch_,ready,stir,coming,places,solids,ROOM} from './world.mjs'
const cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]]
// how far a box (six numbers of b from o on) is from the stretch p0 to p1, q0 to q1 of a sheet spanned by two directions
const off=(b,o,r,u,p0,p1,q0,q1,k)=>{const x=(b[o]+b[o+3])/2,y=(b[o+1]+b[o+4])/2,z=(b[o+2]+b[o+5])/2,ex=(b[o+3]-b[o])/2,ey=(b[o+4]-b[o+1])/2,ez=(b[o+5]-b[o+2])/2,p=r[0]*x+r[1]*y+r[2]*z,ep=Math.abs(r[0])*ex+Math.abs(r[1])*ey+Math.abs(r[2])*ez,q=u[0]*x+u[1]*y+u[2]*z,eq=Math.abs(u[0])*ex+Math.abs(u[1])*ey+Math.abs(u[2])*ez;return Math.hypot(Math.max(p0-p-ep,p-ep-p1,0),Math.max(q0-q-eq,q-eq-q1,0)*k)}
// how far along a direction the farthest corner of a box lies
const to=(b,o,s)=>(s[0]*(b[o]+b[o+3])+s[1]*(b[o+1]+b[o+4])+s[2]*(b[o+2]+b[o+5])+Math.abs(s[0])*(b[o+3]-b[o])+Math.abs(s[1])*(b[o+4]-b[o+1])+Math.abs(s[2])*(b[o+5]-b[o+2]))/2
let was='',before=null,speed=[0,0],ahead=40,now=[],next=[],later=[],first=true,small=0,shown=0
// from here on b.gap says how far each block is (0: it is seen, or its shadow is), b.then how far it will be soon. A block is as near as the nearest of its squares
function look(a0,a1,b0,b1,s){const va=speed[0]*1.5,vb=speed[1]*1.5,close=(b,...v)=>{const g=off(b.box,0,...v);if(g)return g;let m=1e9;for(let o=0;o<b.cells.length&&m;o+=6)m=Math.min(m,off(b.cells,o,...v));return m}
  for(const b of blocks)if(b.box){b.gap=close(b,R,U,a0,a1,b0,b1,1/LOW);b.then=b.gap&&(va||vb)?Math.min(b.gap,close(b,R,U,a0+va,a1+va,b0+vb,b1+vb,1/LOW)):b.gap}
  // what is seen, as the sun sees it: whatever lies before that throws its shadow there
  const q=cross([0,1,0],s),n=Math.hypot(...q)||1,r=q.map(v=>v/n),u=cross(s,r);let p0=1e9,p1=-1e9,q0=1e9,q1=-1e9,back=1e9;const add=(x,y,z)=>{const p=r[0]*x+r[1]*y+r[2]*z,q=u[0]*x+u[1]*y+u[2]*z,d=s[0]*x+s[1]*y+s[2]*z;if(p<p0)p0=p;if(p>p1)p1=p;if(q<q0)q0=q;if(q>q1)q1=q;if(d<back)back=d}
  // (the ground at the corners of the picture: a along r, b up, at the height nought)
  const w=U[0]*U[0]+U[2]*U[2];for(const a of[a0,a1])for(const b of[b0,b1])add(R[0]*a+U[0]*b/w,0,R[2]*a+U[2]*b/w)
  for(const b of blocks)if(b.box&&!b.gap)for(let o=0,c=b.cells;o<c.length;o+=6){if(off(c,o,R,U,a0,a1,b0,b1,1))continue;const m=U[0]*(c[o]+c[o+3])/2+U[2]*(c[o+2]+c[o+5])/2,e=Math.abs(U[0])*(c[o+3]-c[o])/2+Math.abs(U[2])*(c[o+5]-c[o+2])/2,y0=Math.max(c[o+1],(b0-m-e)/U[1]),y1=Math.min(c[o+4],(b1-m+e)/U[1]);if(y1>=y0)for(const y of[y0,y1])for(const x of[c[o],c[o+3]])for(const z of[c[o+2],c[o+5]])add(x,y,z)}
  const k=1/Math.max(.15,Math.hypot(u[0],u[2]));for(const b of blocks)if(b.box&&b.gap&&to(b.box,0,s)>=back){let g=off(b.box,0,r,u,p0,p1,q0,q1,k);if(!g){g=1e9;for(let o=0,c=b.cells;o<c.length&&g;o+=6)if(to(c,o,s)>=back)g=Math.min(g,off(c,o,r,u,p0,p1,q0,q1,k))}b.gap=Math.min(b.gap,g);b.then=Math.min(b.then,b.gap)}}
const lacks=b=>b.box&&b.have<b.lines.length,wants=b=>lacks(b)&&b.lines[b.have][2]>=small
// what is wanted, in order. Of what is seen the large comes before the small; when that is more than five for each character of the picture, the smallest is left out:
// small says from which size on, for what lies round it too
function sortOut(most){now=[];next=[];later=[];small=0;let n=0;const L=[];for(const b of blocks)if(b.box&&!b.gap)for(let k=0;k<b.lines.length;k++)L.push([b,k,b.lines[k][2]])
  L.sort((x,y)=>y[2]-x[2]||x[0].i-y[0].i||x[1]-y[1]);for(const[b,k,size]of L){n+=b.lines[k][1];if(n>most&&n>b.lines[k][1]){small=size*2;break}if(k>=b.have)now.push([b,k])}
  for(const b of blocks)if(b.box&&b.gap&&wants(b))(b.then<=ahead||b.wish?next:later).push(b);const near=(a,b)=>a.then-b.then;next.sort(near);later=solids<=ROOM?later.sort(near):[]}
// room for more: the farthest of what is not wanted soon goes
function clear(to){if(places.used<=to)return;for(const b of blocks.filter(b=>b.have&&b.gap&&b.then>ahead&&!b.wish).sort((a,b)=>b.then-a.then)){if(places.used<=to)return;drop(b)}}
// before every picture. patience: how many milliseconds there are for it; from 1e6 on everything that is seen is waited for, and nothing else is read.
// A world that is no larger than a town (a hundred thousand solids) is read whole before the first one
export function keep({cols,rows,cam,cw,sun,patience,took}){const t=performance.now(),a0=cam[0]*cw-8,b1=-cam[1]*2*cw+8,a1=a0+cols*cw+16,b0=b1-rows*2*cw-16,key=[a0,b0,cw,cols,rows,...R,...sun].join(),wait=patience>=1e6
  if(before){const dt=Math.max(.004,(t-before.t)/1000),go=before.r===R[0]&&before.cw===cw&&Math.abs(a0-before.a0)<cols*cw/2&&Math.abs(b0-before.b0)<rows*cw,k=1-Math.exp(-dt*4);if(go)speed=[(a0-before.a0)/dt,(b0-before.b0)/dt].map((v,i)=>{const s=speed[i]+(v-speed[i])*k;return Math.abs(s)<.05?0:s})}before={t,a0,b0,cw,r:R[0]};ahead=40+3*Math.hypot(speed[0],speed[1]/LOW)+cols*cw/4
  const most=Math.min(ROOM,Math.max(1e5,cols*rows*5));if(first&&!wait&&solids<=1e5)for(const b of blocks)while(lacks(b))more(b);if(key!==was){was=key;look(a0,a1,b0,b1,sun);sortOut(most)}const over=ms=>!wait&&performance.now()-t>ms;let i=0
  for(;i<now.length&&!over(first?700:8);i++){const[b,k]=now[i];if(b.have!==k)continue;if(places.used>=ROOM)clear(ROOM*.9);let to=k+1;for(let j=i+1;j<now.length;j++)if(now[j][0]===b)to=now[j][1]+1;more(b,to)}if(i)now.splice(0,i)
  if(!now.length&&patience<1e6&&!first){for(const[L,ms]of[[next,6],[later,3]]){while(L.length){if(places.used>=ROOM)clear(ROOM*.9);if(places.used>=ROOM)break;const b=L[0];if(!wants(b)){L.shift();b.wish=false;continue}if(!ready(b)){for(let j=0;j<L.length&&coming<3;j++)if(wants(L[j]))fetch_(L[j]);break}if(over(ms))break;more(b)}if(L.length)break}if(places.used>ROOM)clear(ROOM*.95)}
  // (what comes into the picture bit by bit is shown ten times a second and no more, and less often where it takes long: all that is seen is put in order again each time. took: how long)
  if(!now.length||first||t-shown>Math.max(100,took*20)){let came=false;for(const b of blocks)if(b.fresh&&!b.gap){b.fresh=false;came=true}if(came){stir();shown=t}}first=false}
// things of which there are many, each with its place p, by squares of 64 metres: those that may be in the picture, in their own order. by: how many characters beside it still count
export class Strewn{constructor(L){this.L=L;const by=new Map();L.forEach((v,i)=>{const[x,y,z]=v.p,k=Math.floor(x/64)+','+Math.floor(z/64),c=by.get(k);if(!c)by.set(k,{b:[x,y,z,x,y,z],ids:[i]});else{c.ids.push(i);const b=c.b;b[0]=Math.min(b[0],x);b[1]=Math.min(b[1],y);b[2]=Math.min(b[2],z);b[3]=Math.max(b[3],x);b[4]=Math.max(b[4],y);b[5]=Math.max(b[5],z)}});this.by=[...by.values()]}
  seen(cam,cols,rows,cw,by){const m=by*2*cw+1,a0=cam[0]*cw,b1=-cam[1]*2*cw,L=[];for(const c of this.by)if(!off(c.b,0,R,U,a0-m,a0+cols*cw+m,b1-rows*2*cw-m,b1+m,1))for(const i of c.ids)L.push(i);return L.sort((a,b)=>a-b).map(i=>this.L[i])}}
