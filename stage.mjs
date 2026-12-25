// One world as it is seen, in a thread of its own: the screen asks for a picture, this answers with it. The eye turns, draws nearer and flies
// between the whole place and whoever walks without a break. Another version of the world is another stage; the screen changes from one to the other.
import {parentPort} from 'worker_threads';import {fineFor,real,tags} from './engine/type.mjs'
const {halls,prims,mix,TAU}=await import('./engine/solid.mjs'),{title,D,B,roomAt}=await import('./engine/world.mjs'),{scr,look,turn}=await import('./engine/view.mjs'),{S,cast,step,aim,follow,frame}=await import('./engine/game.mjs'),{nearFree,floorAt,stepTo,shutIn}=await import('./engine/nav.mjs'),{T,hear,live,voices,mood:sky,when,beside}=await import('./engine/town.mjs'),{play,touch,me,DO,state:rides,riding,ashore,air}=await import('./engine/play.mjs'),{mark,marked,put,lean,ring,told}=await import('./engine/mark.mjs');S.over=voices
let cols=0,rows=0,fly=null,near=.043,mood=-1,speed=0,at=[0,0],mid=[0,0],start=null
// how much of the picture's foot is covered in the whole view (the talk with the builder): the place lies in what is left above
let low=0
// how wide the whole place is from this side
// (above a talk there is less room: there the roofs count too, so that no tower is cut off, and what is seen lies in the middle)
const corners=()=>{const[w,d]=D.size;return[[-w/2,-d/2],[w/2,-d/2],[w/2,d/2],[-w/2,d/2]].map(([a,b])=>scr(a,0,b,1))},part=()=>Math.min(1,low/20)
const far=()=>{const p=corners(),q=(k,p)=>Math.max(...p.map(v=>v[k]))-Math.min(...p.map(v=>v[k])),was=Math.max(q(0,p)/cols,q(1,p)/rows)*.88;if(!low)return Math.max(.09,was);const h=rows-low,now=Math.max(q(0,p)*.88/cols,q(1,p)*.88/h,Math.min(tall().h/(h-6),q(1,p)*1.3/h));return Math.max(.09,was+(now-was)*part())}
// from the highest roof to the ground's near edge, a little of which may be cut off
const tall=()=>{const y=corners().map(v=>v[1]),lo=Math.min(...y),hi=Math.max(...y),k=(hi-lo)*.06;let a=lo+k;for(const p of tops.values())a=Math.min(a,scr(...p,1)[1]);return{h:hi-k-a,mid:(hi-k+a)/2-scr(0,2,0,1)[1]}}
const middle=()=>{const was=rows*.545;return low?was+((rows-low+4)/2-tall().mid/far()-was)*part():was}
// the whole view drawn nearer with the wheel: the ground under the mouse stays under it, and all the way back the place lies as it did
let zoom=1,goal_=1,anchor=[0,0],focus=[0,0];const most=()=>Math.max(1,far()/.06),wheel=([d,x,y])=>{goal_=Math.max(1,Math.min(most(),goal_*1.25**d));if(goal_<1.03)goal_=1;anchor=[x,y]}
function closer(dt){if(goal_>most())goal_=most();if(zoom===goal_)return;const was=far()/zoom,k=Math.log(goal_/zoom);zoom=Math.abs(k)<.004?goal_:zoom*Math.exp(k*(1-Math.exp(-dt*11)));const now=far()/zoom,u=(anchor[0]-mid[0])*(was-now),v=(anchor[1]-mid[1])*(was-now)*4,q=1-1/zoom;focus=[focus[0]+look.s*u+look.c*v,focus[1]-look.c*u+look.s*v].map((f,i)=>Math.max(-D.size[i]/2*q,Math.min(D.size[i]/2*q,f)))}
// something to be looked at from where one is: a spot, or somebody, who is kept in sight as they go
let seek=null;function toward(q,dt){if(!q){if(seek){goal_=1;anchor=mid}seek=null;return}const e=q.id&&cast.find(c=>c.life===q.id),k=JSON.stringify(q),x=e?e.x:q.at[0],y=(e?e.y:q.at[1])+2.1,z=e?e.z:q.at[2],g=Math.max(1,far()/Math.max(.075,24/cols));if(seek?.k!==k){if(!seek)goal_=g;if(fly<.15){zoom=goal_=g;focus=[x,z]}}seek={k,x,y,z,on:Math.hypot(x-focus[0],z-focus[1])>.05};const s=1-Math.exp(-dt*5);focus=[focus[0]+(x-focus[0])*s,focus[1]+(z-focus[1])*s]}
// where everybody was in the version before this one
function take(s){S.t=s.t;const by=new Map(s.cast.map(c=>[c[0],c]));for(const e of cast){const c=by.get(e===S.hero?'@':e.name);if(!c)continue;if(e!==S.hero){e.was=c;Object.assign(e,{x:c[1],z:c[2],y:c[3],fy:c[3]});continue}const f=stepTo(c[1],c[2],c[3])!==null?[c[1],c[3],c[2]]:nearFree(c[1],c[2],c[3],8)||nearFree(c[1],c[2],floorAt(c[1],c[2],0),14);if(f)Object.assign(e,{x:f[0],y:f[1],fy:f[1],z:f[2],yaw:c[4]})}
  put(s.mark);turn(s.yaw);near=s.near;fly=s.fly;[zoom,goal_,anchor,focus]=s.wide;S.cw=s.cw;const c0=by.get('@');if(s.ride&&c0){S.again={...s.ride};Object.assign(S.hero,{x:c0[1],z:c0[2],y:c0[3],fy:c0[3],yaw:c0[4]})}if(s.cols===cols&&s.rows===rows)S.cam=[...s.cam]
  // something may have been built where the player stood: then the player stands beside it, where one can walk
  const h=S.hero;if(!s.ride&&shutIn(h.x,h.fy,h.z,start)){let best=null;const L=[],pens=[];for(let a=-14;a<=14;a+=.5)for(let b=-14;b<=14;b+=.5)L.push([Math.hypot(a,b),h.x+a,h.z+b]);L.sort((a,b)=>a[0]-b[0]);for(const[,x,z]of L){const y=stepTo(x,z,floorAt(x,z,h.fy-3));if(y===null||pens.some(f=>f.has(Math.floor((x+B)*4),Math.floor((z+B)*4),y,.6)))continue;const pen=shutIn(x,y,z,start);if(!pen){best=[x,y,z];break}pens.push(pen)}const[x,y,z]=best||start;Object.assign(h,{x,y,fy:y,z});S.cam=null}}
const state=()=>({t:S.t,cam:S.cam,cols,rows,yaw:look.yaw,near,cw:S.cw,fly,wide:[zoom,goal_,anchor,focus],mark:marked(),ride:rides(),cast:cast.filter(e=>!e.own&&(e.set||e.was)).map(e=>[e===S.hero?'@':e.name,e.x,e.z,e.fy,e.yaw])})
{const h=S.hero,f=nearFree(h.x,h.z,floorAt(h.x,h.z,0),12);if(f)Object.assign(h,{x:f[0],y:f[1],fy:f[1],z:f[2]});S.start=start=[h.x,h.y,h.z]}
const tops=new Map();{const hi=new Float32Array(halls.length+1).fill(3);for(const p of prims)if(p.bb[4]>hi[p.g||0])hi[p.g||0]=p.bb[4];halls.forEach((h,i)=>{if(h.name)tops.set(h.name,[h.x,hi[i+1],h.z])})}
function answer(m){if(m.seek)m.far=true;const first=fly===null,resized=m.cols!==cols||m.rows!==rows;if(resized){if(m.cols!==cols)S.cam=null;cols=m.cols;rows=m.rows}fineFor(cols,rows,m.dots);real(m.real);S.pad=m.pad||0
  if(first){fly=m.far?1:0;near=m.cw;turn(m.yaw);if(m.state)take(m.state)}const dt=first?.001:Math.min(.1,m.dt),h=S.hero,jump=!first&&!T.on&&m.mood!==mood;{const w=m.far?m.pad||0:fly>0?low:0,d=w-low;low=first||fly===0||Math.abs(d)<.3?w:low+d*(1-Math.exp(-dt*9))}mood=m.mood;S.mood=T.on?sky():mood
  fly=Math.max(0,Math.min(1,fly+(m.far?1:-1)*dt/.8));const walking=fly===0;step(dt,walking&&!m.far?m.dir:[0,0],m.run);live(dt);play(dt);if(fly>.35)S.cut=m.seek&&seek?roomAt(seek.x,seek.y-2.1,seek.z)?.v??-1:-1
  // turning eases in and out; so does coming nearer
  let left=((m.yaw-look.yaw)%TAU+TAU*1.5)%TAU-TAU/2;const want=Math.max(-1.9,Math.min(1.9,left*8));speed+=(want-speed)*Math.min(1,dt*16);let yaw=look.yaw+speed*dt;if(Math.abs(left)<.002||left*(left-speed*dt)<=0){yaw=m.yaw;speed=0}
  // up in the air the eye draws back, so that the ground below is seen too
  const a=air(),high=a?a.up:0,goal=high>.5?Math.max(m.cw,(high*.87+8)/(rows*1.05)):m.cw;S.up=(S.up||0)+(Math.min(1,high/10)-(S.up||0))*Math.min(1,dt*3)
  const k=Math.log(goal/near),cw=Math.abs(k)<(high>.5?.03:.004)?high>.5?near:goal:near*Math.exp(k*(1-Math.exp(-dt*(high>.5?2:11)))),moves=yaw!==look.yaw||cw!==near||fly>0&&fly<1||fly>0&&(zoom!==goal_||!!seek?.on)||m.far&&low!==(m.pad||0)||walking&&(h.v>0||h.hidden&&(S.trail?.v.some(v=>Math.abs(v)>2)));near=cw
  S.turning=moves?Math.min(1,S.turning+dt*10):Math.max(0,S.turning-dt*3.5)
  if(walking){zoom=goal_=1;focus=[0,0];aim(yaw,cw);follow(cols,rows-(m.pad||0));const[x,y]=scr(h.x,h.y+1.1,h.z,cw);at=[x-S.cam[0],y-S.cam[1]]}
  else{if(yaw!==look.yaw)turn(yaw);const e=fly*fly*(3-2*fly);if(m.far){const y=m.seek?(rows-low)*.54:middle(),d=y-mid[1];mid=[cols/2,fly<.1||Math.abs(d)<.3?y:mid[1]+d*(1-Math.exp(-dt*9))];closer(dt);toward(m.seek,dt)}if(fly===1)at=[cols/2,(rows-low)*.62];S.cw=Math.exp(mix(Math.log(cw),Math.log(far()/zoom),e));const a=scr(h.x,h.y+1.1,h.z,S.cw),b=scr(focus[0],2,focus[1],S.cw);S.cam=[0,1].map(i=>mix(a[i]-at[i],b[i]-mid[i],e))}
  // (the picture leans over to a spot that is pointed at; the eye goes on from where it was)
  const eye=S.cam,by=lean(cols,rows-(walking?m.pad||0:Math.round(low)),dt,walking||zoom>1);if(by[0]||by[1])S.cam=[eye[0]+by[0],eye[1]+by[1]];
  S.gaze=m.seek&&seek||null;S.patience=first?150:12;S.names=m.names&&walking;S.quiet=m.quiet;S.near=fly<.3;const F=frame(cols,rows,dt),P=F.P.slice(),Q=F.Q.slice(),spots={};for(const n of m.spots||[]){const p=tops.get(n);if(p){const[x,y]=scr(...p,S.cw);spots[n]=[Math.round(x-S.cam[0]),Math.round(y-S.cam[1])]}}
  const spot=ring(cols,rows),seen=seek&&m.seek?scr(seek.x,seek.y,seek.z,S.cw).map((v,i)=>Math.round(v-S.cam[i])):null;S.cam=eye;
  parentPort.postMessage({P,Q,tags_:tags.splice(0),mark:spot,seen,cols,rows,jump,far:fly,wide:zoom,at:walking?S.title:'',title,spots,yaw:look.yaw,moves,when:when(),by:walking&&T.on&&!riding()?beside():null,me:walking?me():null,air:walking?a:null,touch:walking&&T.on?touch():null,acts:S.acts.splice(0),says:S.says,state:state()},[P.buffer,Q.buffer]);S.says=''}
// the residents' world speaks between two pictures
parentPort.on('message',m=>m.do?DO[m.do]?.():m.wheel?wheel(m.wheel):m.mark?m.mark.tell?parentPort.postMessage({told:told()||{}}):mark(m.mark):m.life?m.life.forEach(l=>{try{hear(JSON.parse(l))}catch(e){parentPort.postMessage({wrong:String(e.stack)})}}):answer(m));parentPort.postMessage({up:true})
