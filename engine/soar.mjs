// What flies, with whoever plays in it: a balloon goes up and down and where the wind takes it, an airship goes up and down and where it is steered,
// an aeroplane runs along till it lifts, keeps going forward as long as it is up, and comes down again to run out. engine/play.mjs asks for one step.
import {TAU,prims,within} from './solid.mjs'
import {zh} from './tongue.mjs'
import {S} from './game.mjs'
import {T,things} from './town.mjs'
import {floorAt} from './nav.mjs'
import {B,SPAN,kindAt,around} from './world.mjs'
import {heightAt} from './melt.mjs'
import {ground} from './view.mjs'
const {abs,sin,cos,min,max,hypot,sign,PI}=Math,near0=a=>{a%=TAU;return a>PI?a-TAU:a<-PI?a+TAU:a},CEIL=60
export const plane=o=>o.lifts==='runway',drifts=o=>!plane(o)&&(o.runs||0)<=4
// how fast it must run before it lifts, and how fast it gathers that on the length of ground it wants
export const lift=o=>(o.runs||40)*.35,gather=o=>lift(o)**2/(.7*(o.runway||120))
const inMap=(x,z)=>abs(x)<B-8&&abs(z)<B-8,sea=(x,z)=>inMap(x,z)&&kindAt(x,z)==='~'&&heightAt(x,z)<=.05
// what it would come down on: the ground, a flat roof, the water
const under=(x,z,y)=>{const g=heightAt(x,z);return!inMap(x,z)?g:sea(x,z)?max(0,floorAt(x,z,y)):max(g,floorAt(x,z,y))}
// the points of it that may touch something: along it, across it, how high
const shapes=new Map();function shape(o){const k=o.id;let P=shapes.get(k);if(P)return P;P=[];const L=o.long,W=o.wide,H=o.high
  if(plane(o)){for(const v of[-.45,-.22,0,.22,.45])P.push([0,1.2,v*L]);for(const u of[-.5,-.25,.25,.5])P.push([u*W,1.1,.14*L],[u*W,H-.3,.14*L]);P.push([0,.45,.2*L])}
  else if(drifts(o)){for(const a of[-.55,.55])for(const b of[-.55,.55])P.push([a,.4,b],[a,1.2,b]);for(let i=0;i<10;i++)for(const[r,h]of[[.22,.36],[.4,.5],[.48,1-W*.5/H],[.3,.95]])P.push([sin(i/10*TAU)*W*r,H*h,cos(i/10*TAU)*W*r]);P.push([0,H,0])}
  else{const r=W/2,y=H-r;for(let v=-.45;v<.46;v+=.075){const q=v>.3||v<-.3?.6:1;P.push([0,y-r*.95*q,v*L],[-r*.9*q,y,v*L],[r*.9*q,y,v*L],[0,H,v*L])}for(const v of[-.03,.06,.15])P.push([0,.5,v*L])}
  shapes.set(k,P);return P}
const solid=(X,Y,Z)=>Y<heightAt(X,Z)||around(X,Z,X,Z).some(i=>{const p=prims[i];return!p.soft&&!p.leaf&&p.bb[1]<Y&&p.bb[4]>Y&&within(p,X,Y,Z,.02)})
function house(X,Y,Z){for(const e of things.values())if(e.o.raise&&e.w){const o=e.o.raise,a=o.turn*PI/180,x=X-o.x,z=Z-o.z;if(Y>o.y&&Y<o.y+4.2&&abs(x*cos(a)-z*sin(a))<o.w/2&&abs(x*sin(a)+z*cos(a))<o.d/2)return true}return false}
// how many of its points are in something
function hits(o,x,y,z,yaw){const s=sin(yaw),c=cos(yaw);let n=0;for(const[u,h,v]of shape(o)){const X=x+u*c+v*s,Z=z-u*s+v*c;if(solid(X,y+h,Z)||house(X,y+h,Z))n++}return n}
export const height=R=>R.y-under(R.x,R.z,R.y)
// up or down by so much; from the ground: off it
export function climb(R,by){const o=R.e.o;if(R.on){if(by<0)return;if(plane(o)){S.says=zh('飞机要跑起来才离得了地：对着空地，按 R 快跑');return}if(R.dry){S.says=zh('没油了');return}R.on=false;R.goal=R.y+4;R.base=R.y;return}
  R.goal=max(under(R.x,R.z,R.y)-1,min(CEIL,R.goal+by))}
export function off(R){R.on=false;R.goal=R.y+12;R.vy=1.5;S.says=zh('离地了：X 升  Z 降')}
// one step in the air. Gives '' as it goes, 'down' when it has landed, or a number: it came down as hard as that
export function soar(R,dt,dir,run){const o=R.e.o,P=plane(o),dry=!!R.dry,g=under(R.x,R.z,R.y),up=R.y-g,runs=o.runs||10,[x0,z0,x1,z1]=SPAN,over=max(x0-R.x,R.x-x1,z0-R.z,R.z-z1),back=()=>atan((x0+x1)/2-R.x,(z0+z1)/2-R.z)
  let to=null;if(dir[0]||dir[1]){const l=hypot(...dir),[x,z]=ground(dir[0]/l,dir[1]/l);to=atan(x,z)}
  if(over>0&&(!R.edge||S.t-R.edge>12)){R.edge=S.t;S.says=P?zh('再过去没有地了，掉头回来'):zh('再过去没有地了')}
  let vx,vz
  if(P){// it goes on by itself; past the edge it comes round
    if(over>0)to=back()
    const low=R.goal<=g+.5,want=low||dry?lift(o)*1.05:runs*(run?.75:.5);R.v+=max(-3*dt,min(gather(o)*dt,want-R.v));if(to!==null){const rate=min(1.3,17/max(6,R.v)),d=near0(to-R.yaw);R.yaw=near0(R.yaw+max(-rate*dt,min(rate*dt,d)));R.bank=d>.05?-1:d<-.05?1:0}else R.bank=0
    vx=sin(R.yaw)*R.v;vz=cos(R.yaw)*R.v}
  else if(drifts(o)){// the wind turns with the height: another height, another way
    const f=(T.sky.from||0)*PI/180,a=atan(-sin(f),cos(f))+up*.04,w=min(runs,(T.sky.wind||0)*.4)*min(1,up/6),k=1-Math.exp(-.8*dt);let X=sin(a)*w,Z=cos(a)*w;if(to!==null){X+=sin(to)*.7;Z+=cos(to)*.7}
    if(R.x>x1&&X>0||R.x<x0&&X<0)X=0;if(R.z>z1&&Z>0||R.z<z0&&Z<0)Z=0;R.wx=(R.wx||0)+(X-(R.wx||0))*k;R.wz=(R.wz||0)+(Z-(R.wz||0))*k;vx=R.wx;vz=R.wz;R.v=hypot(vx,vz)}
  else{let want=0;if(over>0)to=back();if(to!==null&&!dry){const rate=min(.6,8/(o.long||20)+.12),d=near0(to-R.yaw);R.yaw=near0(R.yaw+max(-rate*dt,min(rate*dt,d)));want=runs*(run?.75:.4)*(abs(d)>1?.3:1)}const q=max(1,o.quickens||1);R.v+=max(-q*1.5*dt,min(q*dt,want-R.v));vx=sin(R.yaw)*R.v;vz=cos(R.yaw)*R.v}
  // up and down: gently near the ground
  if(dry)R.goal=g-1;const most=P?3.5:drifts(o)?2:2.5,least=P?(up<5?-1.5:-4):up<4?-.9:-2.2,wish=max(least,min(most,(R.goal-R.y)*.9));R.vy=(R.vy||0)+(wish-(R.vy||0))*(1-Math.exp(-2*dt))
  const go=hypot(vx,vz,R.vy)*dt,n=max(1,Math.ceil(go/.6));let bad=hits(o,R.x,R.y,R.z,R.yaw),went=0
  for(let i=0;i<n;i++){const x=R.x+vx*dt/n,z=R.z+vz*dt/n;let y=R.y+R.vy*dt/n,b=hits(o,x,y,z,R.yaw)
    if(b>bad){const side=hits(o,x,R.y,z,R.yaw)>bad,v=hypot(vx,vz);if(P||side&&v>5)return max(5,hypot(v,R.vy));if(!side){R.goal=R.y;y=R.y;R.vy=0;R.x=x;R.z=z;if(up>1.5||dry)S.says=zh('下面有东西，落不得');if(dry)return 4}else{R.v=0;R.wx=R.wz=0;vx=vz=0;S.says=zh('碰着东西了，升高一点');if(hits(o,R.x,y,R.z,R.yaw)<=bad)R.y=y;else{R.vy=0;R.goal=R.y}}break}
    bad=b;went+=hypot(x-R.x,z-R.z);R.x=x;R.z=z;R.y=y
    const f=under(x,z,y+.3);if(y<=f+.02&&R.vy<=0){const wet=sea(x,z)&&f<=.05;if(!inMap(x,z)||wet){if(P||dry)return P?R.v:3;R.goal=R.y=f+1;R.vy=0;S.says=zh('下面不是地，落不得');break}
      R.y=f;R.far+=went;const hard=-R.vy;R.vy=0;if(hard>3)return hard*2;R.on=true;R.landed=S.t;if(!P)R.v=R.wx=R.wz=0;S.says=zh('落地了');return'down'}}
  R.far+=max(went,P?0:.5*dt);R.went=went;return''}
const atan=Math.atan2
export {hits}
