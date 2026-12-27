// Those who live here, as the world of the residents tells of them (life/host, one JSON a line): who there is, which way each goes and when, how they
// sit, lie, work, take, strike, hide, what they say, what hour it is, what sky. Between two tellings everybody walks by the clock of that world.
import fs from 'fs'
import {TAU,hash} from './solid.mjs'
import {zh} from './tongue.mjs'
import {S,cast,GLY} from './game.mjs'
import {wear,DRESS} from './flesh.mjs'
import {dressed} from './cast.mjs'
import {dyed,absent,kindle} from './eye.mjs'
import {parked,carOf,carsIn,drawn} from './parked.mjs'
import {D,PARTS,attend,whose,bare} from './world.mjs'
import {raise,without} from './nav.mjs'
import {wilds,clear,roam} from './wild.mjs'
import {inHouse,carries} from './play.mjs'
import {V} from './view.mjs'
import {skyAt} from './sky.mjs'
import {scr} from './view.mjs'
import {lay,widthOf,rowsOf,em,isReal} from './type.mjs'
import {vehicle,seats,machine,house,pile,lengthOf,good,sizeOf} from './things.mjs'
import {drawPerson,drawBeast} from './sprite.mjs'
import {way} from './view.mjs'
import {HEAR,weather,forget,burningNow,speaks,hush} from './air.mjs'
export const T={on:false,now:0,speed:0,rest:0,sky:{},pace:6}
export const all=new Map(),things=new Map();let talks=[],GL=null
const letters=()=>GL??=JSON.parse(fs.readFileSync(new URL('./letters.json',import.meta.url),'utf8'))
// a name may have letters in it that nobody had when this was built
const spell=s=>{for(const c of s||'')if(!(c in GLY))GLY[c]=letters()[c]}
// ---- clothes: as they are said; else a figure of the world with this name; else something plain, the same every time
const CLOTH=[[.33,.27,.2],[.24,.27,.33],[.36,.33,.24],[.28,.31,.27],[.38,.26,.21],[.27,.23,.3],[.42,.38,.3],[.22,.24,.24]],HAIR=[[.2,.13,.08],[.32,.2,.11],[.5,.36,.2],[.12,.09,.07],[.42,.3,.18]]
const num=s=>{let h=7;for(const c of s)h=(h*31+c.codePointAt(0))%99991;return h}
function clothe(p){const t='life:'+p.id,n=num(p.id),of=(a,k)=>a[Math.floor(hash(n,k)*a.length)],small=p.stage===1?.68:p.stage===2?.88:p.stage===4?.95:0;let d=p.dress
  // one of a kind: where the kind gives several to choose from, each takes theirs
  if(d){d={...d};for(const k in d)if(Array.isArray(d[k])&&d[k].length&&(typeof d[k][0]!=='number'||k==='tall'||k==='wide'))/* (a list of numbers is a colour, but for how tall and how wide) */d[k]=of(d[k],k.length)}
  else d={top:of(CLOTH,1),leg:of(CLOTH,2),skirt:hash(n,3)<.5?'gown':'coat',hair:of(HAIR,4),...(hash(n,3)<.5?{bun:1}:{}),...(p.stage===4?{hair:[.6,.58,.55]}:{})}
  if(small&&!d.tall)d.tall=small;wear(t,d);dyed();return t}
// the figures of world.js by the region they stand in and their name: one of them may be who is told of
let figures_=null;const figure=p=>{if(!figures_){figures_=new Map();for(const c of cast)if(c.at0&&c!==S.hero){const k=(c.at0.region||'')+'/'+c.name,L=figures_.get(k);if(L)L.push(c);else figures_.set(k,[c])}}return figures_.get(whose(p.id)+'/'+p.name)?.find(c=>!c.life)}
// those of a town that was shut (hear: shut) stand where they were till it tells of them again. since: when it was opened; who is not named soon after that lives there no more
const asleep=new Map(),leave=e=>{const i=cast.indexOf(e);if(i>=0)cast.splice(i,1)}
function person(p){if(strange(p.id))return;spell(p.name);let e=all.get(p.id)||asleep.get(p.id)||!p.dress&&figure(p);asleep.delete(p.id);if(!e)cast.push(e={x:0,y:0,z:0,fy:0,home:[0,0],yaw:0,v:0,ph:hash(num(p.id)),wait:0,to:null});if(!e.t||p.dress){e.t=e.c=e.t0=clothe(p);delete DRESS[e.t+':load']}Object.assign(e,{life:p.id,name:p.name,who:p,set:true,to:null,seed:hash(num(p.id),5)*40});if(!e.body)e.hidden=true;all.set(p.id,e)}
// what they carry is seen in their arms
const laden=e=>{const l=e.body?.load,g=e.life&&inHand.get(e.life);if(g)return carries(e.life,e.t0||e.t,g);if(!l)return e.t0||e.t;const pail=l==='bucket',k=e.t0+(pail?':pail':':load');if(!DRESS[k])DRESS[k]={...DRESS[e.t0],...(pail?{hold:'thing',item:{wide:.32,high:.36,look:'steel'}}:{hold:'crate'})};return k}
// ---- animals, vehicles, machines, houses going up
// (a small thing taken up: where it was built there is nothing now, and it is seen in the hands of whoever has it)
const inHand=new Map(),gone=(o,on)=>{const q=sizeOf(o.id);if(!q||!!q.i.off===on)return;q.i.off=on;hide(q.i,on)},hide=(i,on)=>{const L=[];for(let n=i.a;n<i.b;n++)L.push(n);absent(L,on);without(L,on)}
// (and is not there either when its block has been let go and is read again)
attend({come:({b,k})=>{for(const i of b.goods)if(i.off&&i.at[1]===k)hide(i,true);for(const q of carsIn(b))if(q.off){absent(q.ids,true);without(q.ids,true)}}})
const hands=()=>{inHand.clear();for(const e of things.values())if(e.o.sort==='good'&&e.o.holder)inHand.set(e.o.holder,e)}
// (where it was built the residents' world still has it in the way, and puts it beside itself: it stands where it was left: play.mjs says where)
// a car that was only built and has become one that goes (parked.mjs): it is no longer there as it was built; its lamps on the ground go out when it leaves its place
const freed=(o,on)=>{const q=carOf(o.id);if(!q)return;if(on)for(const k of['long','wide','high'])o[k]=q[k];if(!!q.off===on)return;q.off=on;absent(q.ids,on);without(q.ids,on);if(!on)dim(q,false)}
const dim=(q,on)=>{if(!!q.dark===on)return;q.dark=on;for(const i of q.lamps)kindle(i,!on)}
function thing(o){if(strange(o.id))return;if(o.sort==='vehicle')freed(o,true);spell(o.name);if(o.sort==='good'){const q=sizeOf(o.id);o.high=q?.high||.3;o.deep=q?.deep||.3;o.wide=o.long=o.deep;gone(o,true)}if(o.raise)raise(o.id,o.raise)
  let e=things.get(o.id);const at=e||{x:0,y:0,z:0,fy:0,yaw:0,v:0,ph:hash(num(o.id)),wait:0,to:null,home:[0,0],set:true,hidden:true,t:'thing',c:' ',gone:0,own:true};if(!e){things.set(o.id,at);cast.push(at)}Object.assign(at,{o,name:o.name||'',life:o.sort==='animal'||o.sort==='vehicle'?o.id:'thing',size:Math.max(o.long||0,o.wide||0,o.high||0)*(o.sort==='animal'?2:1)});at.draw=DRAW[o.sort];at.seen_=SEEN_[o.sort];if(o.sort==='good'){at.w=null;at.laid=0;at.name='';good(o);dyed();hands()}if(at.w&&at.draw){at.draw(0);dyed()}}
const DRAW={
  // what goes on wheels has limbs; its people are not among them (seen_ below)
  vehicle(t){const o=this.o,w=this.w||{},q=carOf(o.id);if(q)dim(q,Math.hypot(this.x-q.x,this.z-q.z)>1);const l=q?drawn(q):vehicle(o,{turn:this.gone,t:t+o.seed*9,go:this.v>0,out:w.out});if(w.tipped)l.forEach(p=>{const f=v=>[-v[1],v[0],v[2]];for(const k of['x','y','z'])p[k]=f(p[k]);for(const k of['a','c']){const q=f(p[k]);p[k]=[q[0]+o.high/2,q[1]+o.wide/2,q[2]]}});return l},
  machine(t){return machine(this.o,{t,turns:this.w?.turns})},good(){return good(this.o)},site(){const h=hourNow(),s=Math.sin(this.yaw),c=Math.cos(this.yaw),at=e=>{const x=e.x-this.x,z=e.z-this.z;return Math.hypot(x*c-z*s,x*s+z*c-this.o.long/2+.3)<1.5&&Math.abs(e.y-this.y)<1.4},x=-V[0],z=-V[2];return house({...this.o,lit:h<6.5||h>18,eye:inHouse()===this.o?[x*c-z*s,x*s+z*c]:null,ajar:at(S.hero)||[...all.values()].some(e=>e.body&&!e.hidden&&at(e))})},pile(){return pile(this.o)}}
// the pictures of an animal and whoever rides it, and of a cart with its people and what draws it, the farther first: who sits on this side of its middle is before it, who sits beyond behind it
const SEEN_={animal(t){const w=this.w,o=this.o,on=this.aboard?.[0];return[{art:drawBeast(o,way(this,this.yaw),{e:this,ph:this.ph,go:this.v>0,run:!!w?.run||this.v>3.2,doing:w?.doing,fly:this.air||0,glide:this.glide,t:t+o.seed*40,rider:on&&laden(on)}),x:this.x,y:this.y,z:this.z}]},
  vehicle(t){const o=this.o,w=this.w||{},S_=seats(o),s=Math.sin(this.yaw),c=Math.cos(this.yaw),L=[{limbs:this.draw(t),solid:o.goes==='rail',x:this.x,y:this.y,z:this.z,d:0}],put=(art,x,y,z)=>{const X=x*c+z*s,Z=-x*s+z*c;L.push({art,x:this.x+X,y:this.y+y,z:this.z+Z,d:V[0]*X+V[2]*Z})},go=this.v>0
    if(!w.tipped){let k=0;for(const e of this.aboard||[]){const q=S_[k++];if(!q)break;const n=laden(e),u=DRESS[n]?.tall||1,sits=q.how==='sit',dir=way(e,this.yaw+(q.yaw||0),'dir_'),v={e,ph:e.ph+(this.ph-e.ph),t:t+k*7};put(q.how==='bike'?drawPerson(n,dir,{...v,pose:'ride',u:.56}):q.how==='push'?drawPerson(n,dir,{...v,go,pose:go?'':'work'}):drawPerson(n,dir,sits?{...v,pose:'aboard',u:.53*u}:{...v,pose:w.out&&k>1?'work':''}),q.x,q.how==='push'?0:q.how==='bike'?q.y-.5:sits?q.y-.45*u:q.y,q.z)}}
    const T_=[...(w.team||[]).map(i=>things.get(i)).filter(Boolean),...(o.pulled||[]).map(o=>({o}))];T_.forEach((e,i)=>{const n=lengthOf(e.o),side=T_.length>1?(i%2?1:-1)*.42:0;put(drawBeast(e.o,way(e,this.yaw,'dir_'),{e,ph:this.ph+i*.3,go,run:this.v>3.2,t:t+i}),side,0,o.long/2+n*.55+.15+(i>>1)*(n+.3))});return L.sort((a,b)=>b.d-a.d)}}
// ---- hearing. A world that has grown has a town in every region: `of` says whose a line is (engine/air.mjs), the names in it say it themselves. One of them leads, S.lead: the
// one whoever plays is in. Its clock and its sky are everybody's, and only with those of its people and things can one have to do
const strange=id=>{const t=whose(id);return t!==''&&!PARTS.some(p=>p.id===t)},from=t=>t.of??=whose([t.a,t.b,...t.lines.map(l=>l[0])].find(i=>i&&i!=='player'))
const lose=(id,e)=>{things.delete(id);cast.splice(cast.indexOf(e),1);if(e.o.sort==='good'){gone(e.o,false);hands()}if(e.o.raise)raise(id,null);if(e.o.sort==='vehicle')freed(e.o,false)}
export function hear(o){const of=o.of||'',his=id=>whose(id)===of;if(of&&!PARTS.some(p=>p.id===of))return;speaks(of);for(const k in o)({open:v=>{for(const e of all.values())if(his(e.life))e.body=null;for(const e of things.values())if(his(e.o.id))e.w=null;for(const[k,e]of things)if(his(k)&&(e.o.sort==='good'||e.o.raise||parked.has(k)))lose(k,e);for(const[k,e]of asleep)if(his(k))e.since=S.t;
    if(of===S.lead)clear();if(of===S.lead||!T.on){T.now=v.now;T.pace=v.pace}T.on=true;talks=talks.filter(t=>from(t)!==of);forget(of)},person,...HEAR,
  // another town leads from now on; one is shut, and tells nothing till it is opened: its people keep still, its houses stay as they are, its animals, carts and small things are not seen but for what whoever plays is on, and what draws it
  lead:v=>{if(v===S.lead)return;S.lead=v;T.wait=''},
  // how whoever plays lies while they sleep (engine/play.mjs): {rest, turn, up} in a bed, {} where they are; null: they are up
  lies:v=>{T.lies=v},
  shut:v=>{const his=id=>whose(id)===v,on=T.ride||things.get(T.aboard?.id),kept=new Set([on,...(on?.w?.team||[]).map(i=>things.get(i))]);for(const[k,e]of all)if(his(k)){all.delete(k);asleep.set(k,Object.assign(e,{body:null,v:0,pose:e.pose==='sit'||e.pose==='lie'?e.pose:'',since:null}))}for(const[k,e]of things)if(his(k))if(kept.has(e))e.alone=true;else if(!e.o.raise)lose(k,e);talks=talks.filter(t=>from(t)!==v);hush(v)},
  body:v=>{const e=all.get(v.id);if(!e)return;const first=!e.body;e.body=v;e.hidden=!!v.hidden;if(first)e.jump=true},
  thing,put:v=>{const e=things.get(v.id);if(!e)return;const q=carOf(v.id);if(q&&v.way.length===1){const[x,,z]=v.way[0],at=q.at||[q.x,q.y,q.z];if(Math.hypot(at[0]-q.x,at[2]-q.z)<4&&Math.hypot(x-at[0],z-at[2])<4)v.way=[at]}const first=!e.w;e.w=v;e.alone=false;e.laid=0;if(e.slid?.told)e.slid=null;if(e.o.sort==='good')e.jump=true;if(first){e.jump=true;if(e.draw){e.draw(0);dyed()}}},wild:wilds,nothing:id=>{const e=things.get(id);if(e)lose(id,e)},
  hero:v=>{wear('@',v);dyed()},
  gone:id=>{const e=all.get(id);if(e){all.delete(id);cast.splice(cast.indexOf(e),1)}},
  // what the player says is over their head at once, and the other thinks until the answer comes
  mine:v=>{talks.push({at:T.now,of:S.lead,lines:[['player',v.words,T.now,1e4]]});T.wait=v.who},answer:()=>T.wait='',waits:v=>{T.wait=v},note:v=>{S.says=v;T.noted=S.t},aboard:v=>{if(!v||whose(v.id)===S.lead)T.aboard=v},
  talk:v=>{if(v.kind==='say'){v.lines=v.lines.filter(l=>l[0]!=='player');T.wait=''}else if(T.wait&&(v.a===T.wait||v.b===T.wait)&&(v.a==='player'||v.b==='player'))T.wait='';talks.push(v)},sky:v=>{T.sky=v;weather(v)},clock:([now,speed,rest])=>{const d=now-T.now;T.speed=speed;T.told=0;T.rest=rest;if(Math.abs(d)>Math.max(4,speed*.7))T.now=now;else T.slip=d}})[k]?.(o[k])}
// what goes by a line is told by the line's name too
const lineOf=on=>{const t=whose(on);return things.get((t&&t+'/')+'line:'+bare(on))}
// ---- where everybody is now
const swing=(a,b,t)=>{let d=(b-a)%TAU;if(d>Math.PI)d-=TAU;if(d<-Math.PI)d+=TAU;return a+d*t}
export function live(dt){if(!T.on)return;T.told=(T.told||0)+dt;if(T.speed<=60||T.told<.6)T.now+=T.speed*dt;if(T.slip){const d=T.slip*Math.min(1,dt*2);T.now+=d;T.slip-=d}const fast=T.speed>60,now=T.now;if(asleep.size)for(const[k,e]of asleep)if(e.since!==null&&!(S.t-e.since<2)){asleep.delete(k);leave(e)}
  for(const e of all.values()){const b=e.body;if(!b||b.hidden)continue;const W=b.way,t=b.t,n=W.length;let x,y,z,yaw=b.turn*TAU/360,go=false,pace=0,p,since,low=false
    if(n>1&&now<t[n-1]){let i=1;while(i<n-1&&t[i]<=now)i++;const A=W[i-1],B=W[i],k=t[i]>t[i-1]?Math.max(0,Math.min(1,(now-t[i-1])/(t[i]-t[i-1]))):1;x=A[0]+(B[0]-A[0])*k;y=A[1]+(B[1]-A[1])*k;z=A[2]+(B[2]-A[2])*k;go=now>t[0]&&Math.hypot(B[0]-A[0],B[2]-A[2])>.01;pace=Math.hypot(B[0]-A[0],B[2]-A[2])/Math.max(1e-6,t[i]-t[i-1])*T.speed;yaw=go?Math.atan2(B[0]-A[0],B[2]-A[2]):e.yaw;p=''}
    else{const q=b.rest&&(b.pose==='sit'||b.pose==='lie')?b.rest:null;[x,y,z]=q||W[n-1];p=b.pose==='stand'?'':b.pose;if(q&&p==='sit')y-=.45*(DRESS[e.t]?.tall||1);if(p==='hide')since=(now-t[n-1])/T.pace}
    // what they do with their hands, one thing after another, each from its own moment; how they go when nobody is to see them
    if(!go&&b.acts)for(const[at,a]of b.acts)if(at<=now&&a){p=a;since=(now-at)/T.pace}else if(at<=now)p=b.pose==='stand'?'':b.pose;if(go&&b.low)for(const[f,u,g]of b.low)if(now>=f&&now<=u){p=g;low=true}e.since=since
    const d=Math.hypot(x-e.x,z-e.z),far=d>2.5||e.jump||fast,k=far?1:1-Math.exp(-10*dt);e.jump=false;const m=far?0:d*k;e.x+=(x-e.x)*k;e.z+=(z-e.z)*k;e.y+=(y-e.y)*k;e.fy=y;e.yaw=far&&!go?yaw:swing(e.yaw,yaw,1-Math.exp(-8*dt));e.v=go&&!fast?!low&&(b.load==='bucket'||pace>2.1)?3.2:1.2:0;e.ph+=(go?m:0)/((e.v>2.9?2.5:low?1:1.35)*(DRESS[e.t]?.tall||1));e.pose=p==='look'&&says(e.life)?'talk':p||(says(e.life)&&!go?'talk':'');e.t0??=e.t;const l=laden(e);if(l!==e.t)e.t=l}
  // the rest, by the same clock; then who is on what
  for(const e of things.values()){const w=e.w;if(e.laid)continue;if(!w){e.hidden=true;continue}if(e===T.ride||e.slid){e.aboard=null;e.hidden=false;continue}if(e.held&&S.t-e.held<4&&(w.rider==='player'||w.driver==='player')){e.speed=e.v=0;e.aboard=null;continue}const W=w.way,t=w.t,n=W.length;const F=w.faces;/* (which way it points at each of them: what is long turns with its rails) */let[x,y,z]=W[n-1],yaw=(F?F[n-1]:w.turn)*TAU/360,go=false;if(n>1&&now<t[n-1]){let i=1;while(i<n-1&&t[i]<=now)i++;const A=W[i-1],B=W[i],k=t[i]>t[i-1]?Math.max(0,Math.min(1,(now-t[i-1])/(t[i]-t[i-1]))):1;x=A[0]+(B[0]-A[0])*k;y=A[1]+(B[1]-A[1])*k;z=A[2]+(B[2]-A[2])*k;const d=Math.hypot(B[0]-A[0],B[2]-A[2]);go=now>t[0]&&d>.01;if(F)yaw=swing(F[i-1]*TAU/360,F[i]*TAU/360,k);else if(go)yaw=Math.atan2(B[0]-A[0],B[2]-A[2]);else yaw=e.jump?yaw:e.yaw;e.speed=go?d/Math.max(.01,t[i]-t[i-1])*T.pace:0}else e.speed=0
    const o=e.o;e.air=0;e.glide=false
    // birds: from place to place through the air, and now and then a round over it
    if(o.flies&&o.sort==='animal'&&w.doing!=='sleep'){if(n>1&&now<t[n-1]&&t[n-1]>t[0]){const L=Math.hypot(W[n-1][0]-W[0][0],W[n-1][2]-W[0][2]);if(L>6){const k=(now-t[0])/(t[n-1]-t[0]);y+=Math.min(9,1+L*.16)*Math.sin(Math.max(0,Math.min(1,k))*Math.PI);e.air=k>0&&k<1?1:0}}
      else if(w.doing==='about'&&/gull|crow|hawk/.test(o.species+(o.like||''))){const c=now/(18*60)+o.seed*7,q=c%1;if(hash(Math.floor(c),o.seed*999)<.55&&q<.9){const up=Math.min(1,q*12,(.9-q)*12),a=(S.t*.32+o.seed*9)*(o.seed<.5?1:-1),r=(5+o.seed*9)*up;x+=Math.cos(a)*r;z+=Math.sin(a)*r;y+=(6+o.seed*8)*up;yaw=Math.atan2(-Math.sin(a),Math.cos(a))+(o.seed<.5?0:Math.PI);e.air=1;e.glide=Math.sin(S.t*.7+o.seed*20)>-.2}}}
    const d=Math.hypot(x-e.x,z-e.z),far=d>4+(e.speed||0)||e.jump||fast,k=far?1:1-Math.exp(-10*dt),m=far?0:d*k;e.jump=false;const sinks=o.goes==='water'?Math.sin(S.t*1.1+o.seed*9)*.035*Math.min(3,1+(T.sky.wind||0)*.2):0;e.x+=(x-e.x)*k;e.z+=(z-e.z)*k;e.fy=y;e.y+=(y+sinks-e.y)*(far?1:1-Math.exp(-14*dt));e.yaw=far?yaw:swing(e.yaw,yaw,1-Math.exp(-(o.sort==='vehicle'&&!w.faces?3:8)*dt*(o.long>14&&!w.faces?.35:1)));e.v=(go||e.air)&&!fast?e.speed||1:0;e.gone+=m;e.ph+=m/(o.sort==='vehicle'?1.9:Math.max(.12,(o.high||1)*(w.run?1.7:.98)));e.aboard=null;e.hidden=false}
  for(const e of all.values()){const b=e.body;if(!b)continue;const on=b.aboard||(b.ride&&now>=b.ride[1]&&now<b.ride[2]?b.ride[0]:''),v=on&&(things.get(on)||lineOf(on));e.riding=!!v;if(b.hidden&&!v)continue;if(v){(v.aboard??=[]).push(e);e.hidden=true;e.x=v.x;e.y=v.y;e.z=v.z}else if(!b.hidden)e.hidden=false}
  for(const v of things.values())if(v.o.sort==='vehicle'){for(const i of v.w?.team||[]){const e=things.get(i);if(e)e.hidden=true}if(v.aboard&&v.w?.driver)v.aboard.sort((a,b)=>(b.life===v.w.driver)-(a.life===v.w.driver))}
  roam(dt);if(talks.length>40||talks.length&&now>talks[0].at+900)talks=talks.filter(t=>now<t.at+900)}
// ---- what is being said, over the heads
const line=id=>{let r=null;for(const t of talks)for(const l of t.lines)if(l[0]===id&&T.now>=l[2]&&T.now<l[2]+Math.max(18,Math.min(l[3],9*T.pace)))r=l;return r||(T.wait===id?[id,'……']:null)},says=id=>!!line(id)
export function voices(P,Q,cols,rows,near){if(!T.on||T.speed>60||S.quiet)return;const h=S.hero,o=S.gaze||h,L=near.filter(e=>(e.life||e===h)&&Math.hypot(e.x-o.x,e.z-o.z)<14).map(e=>[e,line(e===h?'player':e.life)]).filter(e=>e[1]).sort((a,b)=>Math.hypot(a[0].x-o.x,a[0].z-o.z)-Math.hypot(b[0].x-o.x,b[0].z-o.z)).slice(0,6);if(!L.length)return;const G=letters(),had=[]
  for(const[e,l]of L){const[x0,y0]=scr(e.x,e.y+(e.pose==='sit'||e.pose==='hide'?1.45:e.pose==='lie'||e.pose==='fall'?1:2),e.z,S.cw),R=[],up=rowsOf()+(isReal()?0:1),most=Math.min(cols-12,em()*14);let s='';for(const c of l[1]){if(widthOf(G,s+c)>most){const m=c>' '&&c<'\x7f'&&/^(.*\S) +([!-~]{1,24})$/.exec(s);/* (a word is not broken in two) */if(m){R.push(m[1]);s=m[2]}else{R.push(s);s='';if(c===' ')continue}}s+=c}R.push(s);const w=Math.max(...R.map(r=>widthOf(G,r))),X=Math.max(4,Math.min(cols-w-4,Math.round(x0-S.cam[0])-(w>>1)));let Y=Math.round(y0-S.cam[1])-R.length*up;for(let k=0;k<5;k++)for(const[a,b,c,d]of had)if(X<a+c+3&&a<X+w+3&&Y<b+d&&b<Y+R.length*up)Y=b-R.length*up-1;if(Y<1||Y>rows)continue;had.push([X,Y,w,R.length*up]);R.forEach((r,i)=>lay(P,Q,cols,rows,G,r,X+(w-widthOf(G,r)>>1),Y+i*up,e===h?0xe8c890:0xe6e2d2,{shade:.3,one:`${e.life||0} ${l[2]}`}))}}
// ---- the hour
export const hourNow=()=>T.now/3600%24,mood=()=>skyAt(T.sky.light??hourNow(),T.sky.season,T.sky)
const SEASON=()=>[zh('春'),zh('夏'),zh('秋'),zh('冬')]
export const when=()=>{if(!T.on)return'';const h=hourNow(),k=T.sky,s=k.season===undefined?'':SEASON()[Math.round(k.season)%4],w=(k.rain||0)>.05?(k.snow?(k.rain>.6?zh('大雪'):zh('小雪')):k.rain>.6?zh('大雨'):zh('小雨')):(k.cloud||0)>.5?zh('阴'):(k.cloud===undefined?'':zh('晴'));return zh`${s?s+'  ':''}第 ${Math.floor(T.now/86400)+1} 天  ${String(Math.floor(h)).padStart(2,'0')}:${String(Math.floor(h%1*60)).padStart(2,'0')}${w?'  '+w:''}${burningNow().map(b=>'  '+zh`${b}失火`).join('')}`}
// who one could speak to: the nearest within two and a half metres, those before one's face first
export function beside(){const h=S.hero;let best=null,d=2.6;for(const e of all.values()){if(e.hidden||!e.body||Math.abs(e.y-h.y)>1.3||whose(e.life)!==S.lead)continue;const x=e.x-h.x,z=e.z-h.z,r=Math.hypot(x,z),q=r+(r>.5&&(x*Math.sin(h.yaw)+z*Math.cos(h.yaw))/r<0?.8:0);if(q<d){d=q;best=e}}return best&&{id:best.life,name:best.name,doing:best.body.doing}}
