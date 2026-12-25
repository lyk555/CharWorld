// What lives wild round about and is only counted (life/host/Wild.cs says how many of what are where): a few of each are seen. Birds go round over where most of
// them are, fish break the water, small beasts feed and run from whoever comes near. Each of them is the picture's own; only their number is the world's.
import {TAU,hash} from './solid.mjs'
import {S,cast} from './game.mjs'
import {stepTo,floorAt} from './nav.mjs'
import {kindAt,roomAt} from './world.mjs'
import {drawBeast} from './sprite.mjs'
import {way} from './view.mjs'
import {wet} from './play.mjs'
const flocks=new Map(),MOST={bird:22,fish:16,quad:5}
const leave=e=>{const i=cast.indexOf(e);if(i>=0)cast.splice(i,1)}
function one(f,k){const s=hash(k*31+7,f.key),e={o:{...f.o,seed:hash(k,f.key)},seed:s,k,x:f.x,y:0,z:f.z,fy:0,yaw:s*TAU,v:0,ph:s,wait:s*4,to:null,home:[0,0],set:true,hidden:true,t:'thing',c:' ',name:'',own:true,life:'wild',size:1.5,f,seen_(t){return[{x:this.x,y:this.y,z:this.z,art:drawBeast(this.o,way(this,this.yaw),{e:this,ph:this.ph,go:this.v>0,run:this.v>3,doing:this.v>0?'about':'eat',fly:f.o.plan==='bird'?1:0,glide:this.glide,t:t+s*40})}]}};cast.push(e);return e}
export function wilds(L){const had=new Set();for(const g of L){had.add(g.species);let f=flocks.get(g.species);if(!f)flocks.set(g.species,f={o:g,key:[...g.species].reduce((a,c)=>(a*31+c.charCodeAt(0))%9973,7),x:g.x,z:g.z,all:[]});const far=Math.hypot(g.x-f.x,g.z-f.z)>70;f.o=g;f.to=[g.x,g.z];if(far){f.x=g.x;f.z=g.z}const n=Math.min(MOST[g.plan]||5,g.n);while(f.all.length<n)f.all.push(one(f,f.all.length));while(f.all.length>n)leave(f.all.pop())}
  for(const[k,f]of flocks)if(!had.has(k)){f.all.forEach(leave);flocks.delete(k)}}
export const clear=()=>wilds([])
export function roam(dt){const h=S.hero,t=S.t;for(const f of flocks.values()){const d=Math.hypot(f.to[0]-f.x,f.to[1]-f.z),k=d?Math.min(1,dt*1.5/d):0;f.x+=(f.to[0]-f.x)*k;f.z+=(f.to[1]-f.z)*k
  for(const e of f.all)if(f.o.plan==='bird'){const r=5+e.seed*19,w=(.16+.2*hash(e.k,3))*(e.k%3?1:-1),a=t*w+e.seed*40,rise=3.5+hash(e.k,9)*11,x=f.x+Math.cos(a)*r+Math.sin(t*.07+e.k)*6,z=f.z+Math.sin(a)*r*.8+Math.cos(t*.05+e.k*2)*6;e.yaw=Math.atan2(x-e.x,z-e.z);if(e.hidden)e.yaw=0;e.x=x;e.z=z;e.y=Math.max(0,f.o.y||0)+rise+Math.sin(t*.6+e.k)*.8;e.fy=e.y;e.v=1;e.glide=Math.sin(t*.7+e.seed*20)>-.1;e.hidden=false}
    else if(f.o.plan==='fish'){const r=.8+e.seed*5,w=.5/r*(e.k%2?1:-1),near=Math.max(0,1-Math.hypot(e.x-h.x,e.z-h.z)/5),a=t*w+e.seed*30,x=f.x+Math.cos(a)*r*(1+near*2),z=f.z+Math.sin(a)*r*(1+near*2),H=f.o.high,c=t/(6+e.seed*16)+e.seed*9,u=(c%1)*(6+e.seed*16)/.9,up=u<1&&hash(Math.floor(c),e.k)<.6?Math.sin(u*Math.PI)*(.25+H*2):0
      e.hidden=!wet(x,z);e.yaw=Math.atan2(x-e.x,z-e.z);e.x=x;e.z=z;e.y=e.fy=up-H*.42+Math.sin(t*1.3+e.k*2)*H*.18;e.v=1}
    else{const R=Math.hypot(e.x-h.x,e.z-h.z);if(e.hidden||R>80){e.hidden=true;if((e.wait-=dt)>0)continue;e.wait=1+hash(e.k,Math.floor(t))*3;const a=hash(e.k,Math.floor(t*7))*TAU,r=2+hash(Math.floor(t*7),e.k)*22,x=f.x+Math.cos(a)*r,z=f.z+Math.sin(a)*r,q=Math.hypot(x-h.x,z-h.z);if(q<13||q>62)continue;const y=stepTo(x,z,floorAt(x,z,0));if(y===null||kindAt(x,z)!==','||roomAt(x,y+.3,z))continue;Object.assign(e,{x,z,y,fy:y,hidden:false,to:null,wait:2});continue}
      if(R<9&&!(e.flees>t)){const a=Math.atan2(e.x-h.x,e.z-h.z)+(hash(e.k,Math.floor(t))-.5)*.9;e.to=[e.x+Math.sin(a)*14,e.z+Math.cos(a)*14];e.flees=t+2.6}
      if(!e.to){e.v=0;if((e.wait-=dt)<0){e.wait=3+hash(e.k,Math.floor(t))*8;const a=hash(e.k,Math.floor(t*3))*TAU,r=1+hash(e.k,5)*2;e.to=[e.x+Math.cos(a)*r,e.z+Math.sin(a)*r]}continue}
      const a=e.to[0]-e.x,b=e.to[1]-e.z,d=Math.hypot(a,b),v=e.flees>t?5.5:.9;if(d<.15){e.to=null;e.v=0;continue}const s=Math.min(d,v*dt),x=e.x+a/d*s,z=e.z+b/d*s,y=stepTo(x,z,e.fy);if(y===null||roomAt(x,y+.3,z)){e.to=null;e.v=0;continue}e.x=x;e.z=z;e.fy=y;e.y+=(y-e.y)*Math.min(1,dt*12);e.yaw=Math.atan2(a,b);e.v=v;e.ph+=s/(f.o.high*1.6)}}}
