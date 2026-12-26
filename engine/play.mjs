// What whoever is walked with does with the things about them: rides, drives, rows; is stopped by what stands in the way; takes up small things, puts them down,
// throws them; sits down. Where everything is, is worked out here; what may be done, and what comes of it, the world of the residents says (life/host/Acts.cs).
import {TAU,prims,items,marks,within} from './solid.mjs'
import {zh} from './tongue.mjs'
import {S,cast,startOf} from './game.mjs'
import {T,things,all,beside} from './town.mjs'
import {stepTo,floorAt,nearFree} from './nav.mjs'
import {B,D,PARTS,SPAN,whose,bare,kindAt,roomAt,around} from './world.mjs'
import {heightAt,land} from './melt.mjs'
import {ground} from './view.mjs'
import {lengthOf,goodInto} from './things.mjs'
import {DRESS} from './flesh.mjs'
import {dyed} from './eye.mjs'
import {parked,carOf} from './parked.mjs'
import {plane,lift,gather,climb,off,soar,height,drifts} from './soar.mjs'
const PI=Math.PI,near0=a=>{a%=TAU;return a>PI?a-TAU:a<-PI?a+TAU:a},sign=Math.sign,abs=Math.abs
// what the world of the residents is to be told of it, and what there is to say to whoever plays
S.acts=[];S.says='';const act=(kind,who='',detail='')=>{const q=(kind==='shove'||kind==='getdown')&&carOf(who||R?.e.o.id);if(q){const[x,z,y]=detail.split(',').map(Number);q.at=[x,y,-z]}S.acts.push({kind,who,detail})}
const lifeAt=(x,y,z)=>[x,-z,y].map(v=>v.toFixed(2)).join(','),faceOf=yaw=>((yaw*360/TAU-90)%360+360)%360
// ---- how much room a thing takes on the ground: half its length and width about a point before its middle
export function room(e){const o=e.o;let hl=o.long/2,hw=o.wide/2,off=0;if(o.sort==='animal'){hl=o.high*.75;hw=o.high*.2+.04}else if(o.sort==='pile')hl=hw=.8;else if(o.sort==='vehicle'){const n=(e.w?.team||[]).map(i=>things.get(i)?.o).filter(Boolean).concat(o.pulled||[]);if(n.length){const f=Math.ceil(n.length/2)*(Math.max(...n.map(lengthOf))+.3);hl+=f/2;off=f/2}}return{hl,hw,off}}
// how deep a point is in it (nothing or less: outside)
const deep=(e,x,z,m)=>{const r=e.room,a=x-e.x,b=z-e.z,s=Math.sin(e.yaw),c=Math.cos(e.yaw);return Math.min(r.hl+m-abs(a*s+b*c-r.off),r.hw+m-abs(a*c-b*s))}
let lot=[],lotAt=-1;const about=()=>{if(lotAt!==S.t){lotAt=S.t;const h=S.hero;lot=[];for(const e of things.values()){if(!e.w||e.hidden||e.air||e.jump||abs(e.x-h.x)+abs(e.z-h.z)>60)continue;const s=e.o.sort;if(s==='site'||s==='good'||s==='animal'&&e.o.high<.9)continue;e.room=room(e);lot.push(e)}}return lot}
// whoever walks is stopped by it, and can always walk out of it
S.bar=(x0,z0,x,z,y)=>{for(const e of about())if(e.o.goes!=='water'&&e.o.goes!=='air'&&abs(e.y-y)<1.6){const d=deep(e,x,z,.2);if(d>0&&d>deep(e,x0,z0,.2)+1e-6)return true}return false}
// ---- open water: half a metre at a time
import {openAt} from './melt.mjs';const seas=new Map();export const wet=(x,z)=>{const i=Math.floor(x*2),j=Math.floor(z*2),k=i*65536+j;let v=seas.get(k);if(v===undefined){const X=(i+.5)/2,Z=(j+.5)/2;v=abs(X)<B-8&&abs(Z)<B-8&&kindAt(X,Z)==='~'&&openAt(X,Z,D.land)&&!around(X,Z,X,Z).some(n=>{const b=prims[n].bb;return b[4]>-.6&&b[1]<3});seas.set(k,v)}return v}
// ---- riding. R: what, how fast, which way, how far since it was mounted
let R=null;export const riding=()=>R&&!R.left?R:T.aboard||null
// of the town that leads, for with that one alone whoever plays has to do; what they ride they ride on
const ours=id=>whose(id)===S.lead
const mine=()=>{for(const e of things.values())if(e.w&&(e.o.sort==='animal'?e.w.rider:e.o.sort==='vehicle'?e.w.driver:'')==='player'&&(ours(e.o.id)||e===R?.e))return e;return null}
const floats=o=>o.goes==='water',onLine=id=>/^(line|ship):/.test(bare(id))
// how many points of its outline are where it cannot be
function stuck(e,x,z,yaw,y){const o=e.o,{hl,hw,off}=R.room,s=Math.sin(yaw),c=Math.cos(yaw),n=Math.max(2,Math.ceil(hl*2/.6)),w=hw*.8,sea=floats(o);let bad=0,by=null;for(let i=0;i<=n;i++)for(const k of i%n?[-1,1]:[-1,0,1]){const v=off-hl+hl*2*i/n,u=k*w,X=x+u*c+v*s,Z=z-u*s+v*c;let b=sea?!wet(X,Z):stepTo(X,Z,y)===null||!!roomAt(X,y+.3,Z);if(!b)for(const q of about())if(q!==e&&!(e.w.team||[]).includes(q.o.id)&&floats(q.o)===sea&&abs(q.y-y)<1.6&&deep(q,X,Z,.05)>0){b=true;by=q;break}if(b)bad++}return[bad,by]}
function begin(e){const h=S.hero,a=S.again,o=e.o;R={e,v:0,yaw:e.yaw,far:a?.far||0,x:e.x,y:e.fy,z:e.z,back:false,room:room(e)};if(o.goes==='air'){R.on=true;if(a)for(const k of['on','goal','v'])R[k]=a[k]??R[k];else S.says=plane(o)?zh('对着空地按 R 快跑，跑得够快就离地；X 升  Z 降'):drifts(o)?zh('X 升  Z 降；往哪儿飘看风，高低不同风向也不同'):zh('X 升  Z 降，方向键往哪儿开')}else if(a?.v)R.v=a.v;if(a||Math.hypot(h.x-e.x,h.z-e.z)>8+Math.max(o.long,o.wide)/2){R.x=h.x;R.z=h.z;R.y=h.fy;if(a)R.yaw=a.yaw}S.again=null;S.sits=null;h.pose='';T.ride=e;e.slid=null}
function end(){const h=S.hero;if(R&&!R.left)ashore();R=null;T.ride=null;h.hidden=false}
// back on one's feet, wherever that can be
export function ashore(){const h=S.hero,f=nearFree(h.x,h.z,h.fy,4)||nearFree(h.x,h.z,floorAt(h.x,h.z,h.fy+2),12)||startOf(h.x,h.z);if(f)Object.assign(h,{x:f[0],y:f[1],fy:f[1],z:f[2]});h.hidden=false;S.again=null}
const placed=()=>`${lifeAt(R.x,R.y,R.z)},${faceOf(R.yaw).toFixed(1)}`
// off it: to its left first, then all round
export function down(any){if(T.aboard)return alight();if(!R||R.left)return true;if(R.on===false&&!any){S.says=zh('还在天上，按 Z 先落下来');return false}const h=S.hero,{hl,hw,off}=R.e.o.goes==='air'&&!plane(R.e.o)?{hl:1,hw:1,off:0}:R.room,s=Math.sin(R.yaw),c=Math.cos(R.yaw);let at=null;for(let k=0;k<3&&!at;k++)for(const a of[2,1,3,-2,-1,-3,0,4]){const g=a*PI/4,u=Math.sin(g)*(hw+.55+k*.7),v=Math.cos(g)*(hl+.5+k*.7)+off,x=R.x+u*c+v*s,z=R.z-u*s+v*c;let y=null;for(const up of floats(R.e.o)?[1.8,1.2,.6,0]:[0]){const f=floorAt(x,z,R.y+up);if(abs(f-R.y)>2)continue;y=stepTo(x,z,f);if(y!==null)break}if(y===null||!floats(R.e.o)&&roomAt(x,y+.3,z)||S.bar(1e9,1e9,x,z,y))continue;at=[x,y,z];break}
  if(!at&&!any){S.says=zh('这儿下不来，靠边一点');return false}if(at)Object.assign(h,{x:at[0],y:at[1],fy:at[1],z:at[2],yaw:R.yaw,hidden:false});else ashore();act('getdown','',`${placed()},${Math.round(R.far)}`);R.left=S.t;T.ride=null;R.e.held=S.t
  // (its town was shut meanwhile, engine/town.mjs, and says nothing to it: it stays where one got off)
  if(R.e.alone)R.e.w={...R.e.w,rider:'',driver:'',way:[[R.x,R.y,R.z]],t:[T.now],turn:R.yaw*360/TAU};return true}
function wreck(how){act('shove',R.e.o.id,`${placed()},${how}`);S.says=how==='tipped'?zh('翻了'):how==='wrecked'?zh('撞坏了'):zh('摔下来了');down(true)}
// carried by what comes by the clock: where it is they are; beyond the edge of the place one waits at the edge
function carried(){const h=S.hero,a=T.aboard;if(a){S.sits=null;h.pose='';S.on=a.id;S.beside=a.by;const e=things.get(a.id);if(e?.w&&!e.hidden){const c=(v,i)=>Math.max(SPAN[i],Math.min(SPAN[i+2],v));Object.assign(h,{x:c(e.x,0),z:c(e.z,1),fy:e.fy,y:e.y,yaw:e.yaw})}h.v=0;h.hidden=true;return true}if(!(S.t-T.noted<1))S.says=zh('到站了，下车');alight();return false}
// off it: beside it, the nearest to its middle where one can stand
// (where it stops by something, on that side of it first)
function alight(){const h=S.hero,e=things.get(S.on||T.aboard?.id);let at=null;if(e?.w&&!e.hidden){const{hl,hw,off}=room(e),s=Math.sin(e.yaw),c=Math.cos(e.yaw),by=T.aboard?T.aboard.by:S.beside,near=by&&((by[0]-e.x)*c-(by[2]-e.z)*s>0?1:-1);for(const Q of near?[[near],[-near]]:[[1,-1]])for(let k=0;k<8&&!at;k++)for(let i=0;i<=Math.ceil(hl)*2&&!at;i++)for(const q of Q){const v=off+(i%2?1:-1)*Math.ceil(i/2),u=q*(hw+.5+k*.6),x=e.x+u*c+v*s,z=e.z-u*s+v*c;for(const up of[0,.6,1.2,1.8,2.4]){const f=floorAt(x,z,e.fy+up);if(abs(f-e.fy)>3)continue;const y=stepTo(x,z,f);if(y!==null&&!roomAt(x,y+.3,z)&&!S.bar(1e9,1e9,x,z,y)){at=[x,y,z];break}}if(at)break}}
  h.hidden=false;if(at)Object.assign(h,{x:at[0],y:at[1],fy:at[1],z:at[2]});else ashore();S.on=S.beside=null;if(T.aboard){T.aboard=null;S.says='';act('alight','',lifeAt(h.x,h.fy,h.z))}return true}
S.steer=(dt,dir,run)=>{if(T.aboard||S.on)return carried();if(lying())return true;const h=S.hero,e=mine();if(R&&!R.left&&!e&&S.t-(R.miss??=S.t)<2)return true;if(R&&e!==R.e)end();if(R&&!R.left){R.miss=undefined;e.jump=false}if(!e||e.jump){if(S.again&&S.t-(S.again.t??=S.t)>6)ashore();return sitting(dir)||!!S.again}if(!R)begin(e);if(R.left){if(S.t-R.left>5)R=null;return false}
  const o=e.o,legs=o.sort==='animal',sea=floats(o),wheels=o.goes==='wheels',team=(e.w.team||[]).length>0,runs=o.runs||2,walk=Math.min(o.walk||1,runs);R.room=room(e)
  const wings=o.goes==='air'&&plane(o);if(o.goes==='air'&&(!R.on||!wings))return aloft(e,dt,dir,run)
  // where to: the way that is pressed. What rolls backs away a moment when it is pressed the other way and hardly moves, then goes round
  let want=0,turn=0;const empty=o.range!==undefined&&R.far>=o.range;if(empty&&!R.dry){R.dry=true;S.says=zh('没油了')}
  if(dir[0]||dir[1]){const l=Math.hypot(...dir),[x,z]=ground(dir[0]/l,dir[1]/l),to=Math.atan2(x,z),d=near0(to-R.yaw);if(abs(d)<.5)R.round=false
    if(legs||R.round||sea&&o.by==='rider')R.back=false;else if(R.back){R.back=abs(d)>2.2;if(S.t-R.since>1.5){R.back=false;R.round=true}}else if(abs(d)>2.6&&R.v<.8){R.back=true;R.since=S.t}
    turn=R.back?near0(d+PI):d;want=R.back?-Math.min(1.2,walk*.4,team?.5:9):wings?run&&!(S.t-R.landed<3)?lift(o)*1.2:3:run?runs:walk;if(legs&&abs(d)>1.2)want=Math.min(want,.6)}else R.back=R.round=false
  // nothing goes any more that way: a little back, and round
  if(want>0){if(abs(R.v)<.12&&R.went===0||legs&&R.went===0)R.jam=(R.jam||0)+dt;else R.jam=0;if(R.jam>.45){R.jam=0;R.off=S.t+(legs?.7:1.5)}if(R.off>S.t)want=-Math.min(1.1,walk*.5)}
  if(empty)want=0;if(o.by==='wind'&&want>0){const f=(T.sky.from||0)*PI/180,k=Math.cos(R.yaw-Math.atan2(-Math.sin(f),Math.cos(f))),w=T.sky.wind||0;want*=Math.max(.4,Math.min(1.7,(.55+.45*k+.25*(1-abs(k)))*Math.max(.7,Math.min(1.6,w/5))))}
  const q=wings?gather(o):o.quickens||1.5,quick=abs(want)>abs(R.v)&&want*R.v>=0?q:sea?Math.max(.8,q):Math.max(2.5,q*2);R.v+=Math.max(-quick*dt,Math.min(quick*dt,want-R.v))
  const DEG=PI/180,least=legs?200:sea?o.by==='rider'?45:16:o.by==='rider'&&!o.leans?110:22;let rate=Math.min(legs?240:120,Math.max(least,abs(R.v)/Math.max(.3,o.turns||3)/DEG))*DEG
  // too sharp and too fast: what is narrow and high goes over, the rest slides wide
  if(wheels&&!o.leans&&abs(turn)>rate*dt){const stands=o.wide*.5/Math.max(.3,o.high*.45),most=9.8*Math.min(.8,stands);if(abs(R.v)*rate>most){if(stands<.8&&abs(R.v)*rate>most*1.15){R.lean=(R.lean||0)+dt;if(R.lean>.45)return wreck('tipped'),true}rate=most/abs(R.v)}else R.lean=0}
  let[bad]=stuck(e,R.x,R.z,R.yaw,R.y);if(turn&&(want||R.v)){const yaw=R.yaw+Math.max(-rate*dt,Math.min(rate*dt,turn)),[b]=stuck(e,R.x,R.z,yaw,R.y);if(b<=bad){R.yaw=near0(yaw);bad=b}
    // wedged: round all the same, where a hand's breadth to some side makes room
    else if(sea||R.went===0){const s=Math.sin(yaw),c=Math.cos(yaw);for(const[u,v]of sea?[[.03,0],[-.03,0],[.1,0],[-.1,0],[0,-.03],[0,.03]]:[[0,-.1],[0,.1],[.1,0],[-.1,0]]){const x=R.x+u*c+v*s,z=R.z-u*s+v*c,y=sea?0:stepTo(x,z,R.y);if(y===null||abs(y-R.y)>.19)continue;const[b]=stuck(e,x,z,yaw,y);if(b<=bad){R.x=x;R.z=z;R.y=y;R.yaw=near0(yaw);bad=b;break}}}}
  const L=abs(R.v)*dt,n=Math.max(1,Math.ceil(L/.12));let went=0;for(let i=0;i<n&&L>1e-5;i++){const s=L/n*sign(R.v),x=R.x+Math.sin(R.yaw)*s,z=R.z+Math.cos(R.yaw)*s,go=(x,z)=>{const y=sea?0:stepTo(x,z,R.y),[b,by]=stuck(e,x,z,R.yaw,y??R.y);if(b>bad||y!==null&&!legs&&!sea&&abs(y-R.y)>.19)return[false,by];bad=b;went+=Math.hypot(x-R.x,z-R.z);R.x=x;R.z=z;if(y!==null)R.y=y;return[true]}
    const[ok,by]=go(x,z);if(ok)continue;if(legs&&(go(x,R.z)[0]||go(R.x,z)[0]))continue
    // against what: another cart is shoved along or both are broken; a wall breaks what comes fast
    const v=abs(R.v);if(by?.o.sort==='vehicle'&&!legs&&!by.w.driver&&v>1&&!onLine(by.o.id)){const a=o.long*o.wide*o.high,m=by.o.long*by.o.wide*by.o.high,u=1.25*a*R.v/(a+m);by.slid={x:Math.sin(R.yaw)*u,z:Math.cos(R.yaw)*u,hard:v>5};R.v=(a-.25*m)*R.v/(a+m);if(v>5)return wreck('wrecked'),true}else{if(v>7&&!legs&&!sea)return wreck('wrecked'),true;R.v=0}break}
  R.far+=went;R.went=went<1e-4?0:went;if(went<L*.4&&abs(R.v)>.3)R.v*=Math.exp(-9*dt);if(wings&&!empty&&want>lift(o)&&R.v>=lift(o))off(R)
  // whoever stands before it
  if(abs(R.v)>2)for(const p of all.values()){if(p.hidden||!p.body||abs(p.y-R.y)>1.2||S.t-(p.hit||-9)<1.5)continue;e.room=R.room;if(deep(e,p.x,p.z,.1)>0){p.hit=S.t;act('runover',p.life,abs(R.v).toFixed(1));R.v*=.35}}
  if(abs(R.v)>2)for(const p of things.values()){if(p.hidden||p.o.sort!=='animal'||p.o.tame!==false||p.o.flies||p.o.high<.5||abs(p.y-R.y)>1.2||S.t-(p.hit||-9)<1.5)continue;e.room=R.room;if(deep(e,p.x,p.z,.2)>0){p.hit=S.t;act('strike',p.o.id,abs(R.v).toFixed(1));R.v*=.5}}
  Object.assign(e,{x:R.x,z:R.z,fy:R.y,yaw:R.yaw,hidden:false,v:abs(R.v)>.05?Math.max(.2,abs(R.v)):0,speed:abs(R.v),gone:e.gone+went*sign(R.v),ph:e.ph+went/(legs?Math.max(.12,o.high*(abs(R.v)>3.2?1.7:.98)):1.9)})
  e.y+=(R.y+(sea?Math.sin(S.t*1.1+o.seed*9)*.035*Math.min(3,1+(T.sky.wind||0)*.2):0)-e.y)*(1-Math.exp(-14*dt));Object.assign(h,{x:R.x,z:R.z,fy:R.y,y:e.y,yaw:R.yaw,v:0,hidden:true});return true}
// up in the air, or standing under its balloon
function aloft(e,dt,dir,run){const o=e.o,h=S.hero;if(o.range!==undefined&&R.far>=o.range&&!R.dry){R.dry=true;S.says=zh('没油了，往下掉')}
  if(R.on){R.v=0;R.went=0;if((dir[0]||dir[1])&&S.t-(R.told||-9)>6){R.told=S.t;S.says=zh('还在地上，按 X 升起来')}}
  else{const x=R.x,z=R.z,r=soar(R,dt,dir,run),m=Math.hypot(R.x-x,R.z-z);e.gone+=m;if(typeof r==='number'){// it lies on the ground, off whatever it struck: back along the way it came
      const s=Math.sin(R.yaw),c=Math.cos(R.yaw);let at=null;for(let k=0;k<26&&!at;k++)for(const u of[0,3,-3,7,-7]){const x=R.x-s*k+c*u,z=R.z-c*k-s*u,y=stepTo(x,z,heightAt(x,z));if(y!==null&&!stuck(e,x,z,R.yaw,y)[0]){at=[x,y,z];break}}
      if(!at){const f=nearFree(R.x,R.z,heightAt(R.x,R.z),14)||startOf(R.x,R.z);at=[f[0],f[1],f[2]]}[R.x,R.y,R.z]=at;Object.assign(h,{x:R.x,z:R.z,y:R.y,fy:R.y});R.on=true;return wreck('crashed,'+r.toFixed(1)),true}}
  Object.assign(e,{x:R.x,z:R.z,fy:R.y,y:R.y,yaw:R.yaw,hidden:false,v:R.on?0:Math.max(1,R.v),speed:R.v});Object.assign(h,{x:R.x,z:R.z,fy:R.y,y:R.y,yaw:R.yaw,v:0,hidden:true});return true}
// how high one is, flying (null: not in what flies)
export const air=()=>R&&!R.left&&R.e.o.goes==='air'&&R.on!==undefined?{up:R.on?0:Math.max(0,height(R)),on:R.on,v:abs(R.v)}:null
// what lies about or can be sat on, by the four metres: each in all the squares that are no farther from it than r
const by4=(L,r)=>{const M=new Map(),f=v=>Math.floor(v/4);for(const q of L)for(let x=f(q.p[0]-r),a=f(q.p[0]+r);x<=a;x++)for(let z=f(q.p[2]-r),b=f(q.p[2]+r);z<=b;z++){const k=x*65536+z,l=M.get(k);if(l)l.push(q);else M.set(k,[q])}return h=>M.get(f(h.x)*65536+f(h.z))||[]}
// ---- sitting down where there is a seat that nobody has
const seatsBy=by4(marks.filter(m=>m.kind==='seat'),1.3),seats=()=>{const o=inHouse();if(!o)return seatsBy(S.hero);const r=o.raise,a=r.turn*PI/180,c=Math.cos(a),s=Math.sin(a);return(r.fits||[]).filter(f=>f.k==='seat').map(f=>({kind:'seat',turn:r.turn+f.turn,p:[r.x+f.at[0]*c+f.at[1]*s,r.y+.63,r.z-f.at[0]*s+f.at[1]*c]}))}
const seat=()=>{const h=S.hero;let best=null,d=1.2;for(const m of seats())if(m.kind==='seat'&&abs(m.p[1]-.45-h.fy)<.6){const r=Math.hypot(m.p[0]-h.x,m.p[2]-h.z);if(r<d&&!cast.some(e=>e!==h&&!e.hidden&&!e.own&&Math.hypot(e.x-m.p[0],e.z-m.p[2])<.35&&abs(e.y-h.y)<1)&&!items.some(i=>i.off&&Math.hypot(i.p[0]-m.p[0],i.p[2]-m.p[2])<.8)){d=r;best=m}}return best}
export function sit(){const h=S.hero,m=seat();if(!m)return;S.sits={m,from:[h.x,h.fy,h.z]};h.pose='sit'}
export function rise(){const h=S.hero,s=S.sits;if(!s)return;S.sits=null;h.pose='';Object.assign(h,{x:s.from[0],fy:s.from[1],y:s.from[1],z:s.from[2]})}
function sitting(dir){const s=S.sits,h=S.hero;if(!s)return false;if(dir[0]||dir[1]){rise();return false}const p=s.m.p;Object.assign(h,{x:p[0],z:p[2],fy:s.from[1],y:p[1]-.45*(DRESS['@']?.tall||1),yaw:s.m.turn*TAU/360,v:0});return true}
// ---- asleep: they lie, in the bed the town says or where they are, till it says they are up; then they stand beside it. No key moves them. The eye stays where it is and comes after (S.trail)
// (on the floor: where there is room for them, a step aside at most, and across the picture if it can be: seen from the feet up, one who lies looks as if they stood)
function roomy(h){const[c,d]=ground(1,0),y=h.fy,free=(x,z,a,k)=>stepTo(x+Math.sin(a)*k,z+Math.cos(a)*k,y)!==null;let best=[h.x,y,h.z,h.yaw],least=9
  for(const r of[0,.5,1])for(let b=0;b<(r?TAU-.1:.1);b+=PI/4){if(r&&!(free(h.x,h.z,b,r/2)&&free(h.x,h.z,b,r)))continue;const x=h.x+Math.sin(b)*r,z=h.z+Math.cos(b)*r
    for(let t=0;t<12;t++){const a=h.yaw+t*PI/6,n=r+1-abs(Math.sin(a)*c+Math.cos(a)*d);if(n<least-.01&&[-.8,-.4,.4,.8].every(k=>free(x,z,a,k))){least=n;best=[x,y,z,a]}}}return best}
function lying(){const h=S.hero,l=T.lies,s=S.lies;if(R&&!R.left)return false
  if(!l){if(!s)return false;S.lies=S.trail=null;h.pose='';const[x,y,z]=s.up,f=stepTo(x,z,y)!==null?s.up:nearFree(x,z,y,4);if(f)Object.assign(h,{x:f[0],y:f[1],fy:f[1],z:f[2]});return false}
  if(s?.of!==l){rise();const at=[h.x,h.fy,h.z],to=l.rest?[...l.rest,l.turn*TAU/360]:roomy(h);S.lies={of:l,at:to,up:l.up||at};S.trail=null}
  const{at,up}=S.lies;Object.assign(h,{x:at[0],y:at[1],z:at[2],fy:up[1],yaw:at[3],pose:'lie',v:0,vel:[0,0],still:0});return true}
// ---- small things
const goods=new Map(items.filter(i=>i.t==='good').map(i=>[i.id,i])),goodsBy=by4([...goods.values()],1.5);let fly=null
export const held=()=>{for(const e of things.values())if(e.o.sort==='good'&&e.o.holder==='player'&&e!==fly?.e&&!e.laid)return e;return null}
// what is seen in somebody's hands: their clothes, and the thing before them
let last='';export const carries=(id,base,e)=>{const k=base+':'+e.o.id;if(!DRESS[k]){const i=goods.get(e.o.id);if(!i)return base;const big=e.o.high>.6;DRESS[k]={...DRESS[base],hold:'thing',item:Object.assign((c,z)=>goodInto(i,big?[0,Math.max(.02,1-e.o.high),z+.3+e.o.deep/2]:[c[0],c[1]-Math.min(.12,e.o.high/2),z+.24+e.o.deep/2]),{wide:e.o.wide||e.o.deep,high:e.o.high})}}return k}
function inHands(){const h=S.hero,e=held(),t=e?carries('player','@',e):'@';if(t!==last){for(const k in DRESS)if(k.startsWith('@:')&&k!==t)delete DRESS[k];last=t;h.t0='@';h.t=t}}
// the nearest that lies about, before one's face first. his: whose
const reach=(his=ours)=>{const h=S.hero;let best=null,d=1.35;const ask=(id,kind,x,y,z)=>{if(abs(y-h.fy)>1.45)return;const a=x-h.x,b=z-h.z,r=Math.hypot(a,b),q=r+(r>.35&&(a*Math.sin(h.yaw)+b*Math.cos(h.yaw))/r<.2?.6:0);if(q<d){d=q;best={id,kind,d}}};for(const i of goodsBy(h))if(!i.off&&his(i.id))ask(i.id,i.kind,...i.p);for(const e of things.values())if(e.o.sort==='good'&&!e.o.holder&&!e.o.broken&&e.w&&his(e.o.id))ask(e.o.id,e.o.kind,e.x,e.y,e.z);return best}
// a table or the like under a point, else the floor
function top(x,z,y){let t=null;for(const i of around(x,z,x,z)){const p=prims[i],h=p.bb[4];if(p.soft||p.leaf||items.some(q=>q.off&&i>=q.a&&i<q.b))continue;if(h>y+.3&&h<y+1.25&&h>(t??-1e9)&&within(p,x,h-.02,z,.01))t=h}return t}
export function putDown(){const h=S.hero,e=held();if(!e)return;const s=Math.sin(h.yaw),c=Math.cos(h.yaw);let at=null;if(e.o.high<.6)for(const f of[.6,.8,.45]){const x=h.x+s*f,z=h.z+c*f,t=top(x,z,h.fy);if(t!==null){at=[x,t,z];break}}if(!at)for(const f of[.6,.45,.3,0]){const x=h.x+s*f,z=h.z+c*f,y=stepTo(x,z,h.fy);if(y!==null){at=[x,y,z];break}}at??=[h.x,h.fy,h.z];lay(e,at,h.yaw);act('putthing',e.o.id,`${lifeAt(...at)},${faceOf(h.yaw).toFixed(0)},`)}
const lay=(e,[x,y,z],yaw)=>{e.laid=S.t;Object.assign(e,{x,y,z,fy:y,yaw,hidden:false})}
export function hurl(){const h=S.hero,e=held();if(!e)return;const s=Math.sin(h.yaw),c=Math.cos(h.yaw);fly={e,v:[s*6,2.4,c*6],p:[h.x+s*.35,h.fy+1.3,h.z+c*.35],y:h.fy}}
function flies(dt){const{e,v,p}=fly;let hit=false;for(let k=0;k<4&&!hit;k++){const d=dt/4;v[1]-=9.8*d;const x=p[0]+v[0]*d,y=p[1]+v[1]*d,z=p[2]+v[2]*d,f=floorAt(x,z,fly.y),solid=around(x,z,x,z).some(i=>{const q=prims[i];return !q.soft&&!q.leaf&&q.bb[1]<y&&q.bb[4]>y&&within(q,x,y,z,.02)});if(solid){hit=true;fly.wall=true}else{p[0]=x;p[1]=y;p[2]=z;if(y<=f+.02&&v[1]<0){p[1]=f;hit=true}}}Object.assign(e,{x:p[0],y:p[1],z:p[2],fy:p[1],yaw:e.yaw+dt*6,hidden:false});if(!hit)return
  const fast=Math.hypot(...v)>4,y=floorAt(p[0],p[2],Math.min(p[1],fly.y+.6)),at=[p[0],y,p[2]];lay(e,at,e.yaw);if(fast&&e.o.breaks)act('breakthing',e.o.id,`${e.o.kind},${lifeAt(...at)},`);else act('putthing',e.o.id,`${lifeAt(...at)},${faceOf(e.yaw).toFixed(0)},`);fly=null}
// ---- each picture, when everybody is where they are
export function play(dt){const h=S.hero
  // whoever plays sits on what they ride
  const by=R&&!R.left?R.e:T.aboard&&things.get(T.aboard.id);if(by){(by.aboard??=[]).unshift(h);h.t0??='@'}inHands();if(fly)flies(dt)
  for(const e of things.values()){if(e.slid){const s=e.slid,v=Math.hypot(s.x,s.z),k=Math.max(0,v-(floats(e.o)?1:s.hard?9:3.5)*dt)/Math.max(v,1e-6);const x=e.x+s.x*dt,z=e.z+s.z*dt,free=floats(e.o)?wet(x,z):stepTo(x,z,e.fy)!==null;if(free){e.x=x;e.z=z}s.x*=k;s.z*=k;if(!s.told&&(!free||v<.05)){s.told=S.t;s.x=s.z=0;act('shove',e.o.id,`${lifeAt(e.x,e.fy,e.z)},${faceOf(e.yaw).toFixed(1)},${s.hard?'wrecked':''}`)}if(s.told&&S.t-s.told>3)e.slid=null}
    // a cart that comes along moves whoever stands before it aside
    else if(e.speed>.2&&!R&&e.o.sort==='vehicle'&&!e.hidden&&!floats(e.o)&&e.o.goes!=='air'&&abs(e.y-h.y)<1.5){e.room=room(e);const d=deep(e,h.x,h.z,.15);if(d>0){const c=Math.cos(e.yaw),s=Math.sin(e.yaw),u=(h.x-e.x)*c-(h.z-e.z)*s,g=(u<0?-1:1)*Math.min(d,dt*4);const x=h.x+g*c,z=h.z-g*s,y=stepTo(x,z,h.fy);if(y!==null)Object.assign(h,{x,z,fy:y})}}}
  const home=inHouse();if(home)S.title=home.name}
// the house somebody of here built that one stands in
export const inHouse=()=>{const h=S.hero;for(const e of things.values())if(e.o.raise&&e.o.finished&&e.w){const o=e.o.raise,a=o.turn*PI/180,x=h.x-o.x,z=h.z-o.z,c=Math.cos(a),s=Math.sin(a);if(abs(h.fy-o.y)<1.2&&abs(x*c-z*s)<o.w/2&&abs(x*s+z*c)<o.d/2)return e.o}return null}
// a car that was only built, come up to: nobody's, so whoever comes to it may have it (the world of the residents makes it one that goes)
const far=(q,h)=>things.has(q.id)||abs(q.y-h.y)>2.2?9:-deep({x:q.x,z:q.z,yaw:q.yaw,room:{hl:q.long/2,hw:q.wide/2,off:0}},h.x,h.z,0)
function find(h){let any=false;for(const q of parked.values()){if(!ours(q.id)||far(q,h)>=1.6)continue;any=true;if(S.t-(q.told??-9)<5)continue;q.told=S.t;const at=`${lifeAt(q.x,q.y,q.z)},${faceOf(q.yaw).toFixed(1)}`;act('found',q.id,`${q.kind},${at}`);act('shove',q.id,at+',')}return any}
// how near one must come to an animal, a cart, a boat to have to do with it
const most=e=>{const o=e.o,rests=!(e.speed>.1);return Math.max(o.sort==='animal'?o.tame!==false?1.7:!o.flies&&o.high>=.5?2.6:0:0,onLine(o.id)&&!e.w.out&&rests?floats(o)?6:3:0,o.rides&&!e.aboard?.length&&rests?floats(o)?2.6:1.6:0)}
// where there is nothing of the town that leads: whose the nearest is that one might have to do with. main.mjs lets that town lead then
function other(h,full){let d=1e9,to;const is=(id,r)=>{if(r<d){d=r;to=whose(id)}},his=id=>!ours(id);for(const e of all.values())if(his(e.life)&&!e.hidden&&e.body&&abs(e.y-h.y)<=1.3){const r=Math.hypot(e.x-h.x,e.z-h.z);if(r<2.6)is(e.life,r)}
  for(const e of things.values()){if(!his(e.o.id)||!e.w||e.hidden||e.air||e.jump||e.slid||abs(e.y-h.y)>2.2||e.o.sort!=='animal'&&e.o.sort!=='vehicle')continue;e.room=room(e);const r=-deep(e,h.x,h.z,0);if(r<most(e))is(e.o.id,Math.max(0,r))}
  for(const q of parked.values())if(his(q.id)){const r=far(q,h);if(r<1.6)is(q.id,Math.max(0,r))}if(!full){const g=reach(his);if(g)is(g.id,g.d)}return to}
let asked=-1,was=null,led='';export function touch(){if(!T.on)return null;if(led!==S.lead){led=S.lead;asked=-1}if(S.t-asked<.15&&S.t>=asked)return was;asked=S.t;const h=S.hero,o={};if(R&&!R.left)return was={riding:R.e.o.id};if(T.aboard)return was={};if(h.mounted||fly||S.lies)return was={};if(S.sits)o.sitting=true;else if(seat())o.seat=true
  let ride=null,d=1e9,beast=null,q=1.7,game=null,g0=2.6;for(const e of things.values()){if(!e.w||e.hidden||e.air||e.jump||e.slid||abs(e.y-h.y)>2.2)continue;const s=e.o.sort;if(s!=='animal'&&s!=='vehicle'||!ours(e.o.id))continue;e.room=room(e);const r=-deep(e,h.x,h.z,0);if(s==='animal'&&e.o.tame!==false&&r<q){q=r;beast=e}if(s==='animal'&&e.o.tame===false&&!e.o.flies&&e.o.high>=.5&&r<g0){g0=r;game=e}if(onLine(e.o.id)&&!e.w.out&&!(e.speed>.1)&&r<(floats(e.o)?6:3))o.line=e.o.id;if(e.o.rides&&!e.aboard?.length&&!(e.speed>.1)&&r<(floats(e.o)?2.6:1.6)&&r<d){d=r;ride=e}}
  const by=beside();if(by)o.by=by.id;let car=false;if(ride)o.ride=ride.o.id;else car=find(h);if(beast)o.beast=beast.o.id;if(game)o.game=game.o.id;const k=held();if(k)o.held=k.o.id;else{const g=reach();if(g)o.good={id:g.id,kind:g.kind}}if(PARTS[1]&&!car&&!(o.by||o.ride||o.line||o.beast||o.game||o.good)){const t=other(h,!!k);if(t!==undefined)o.other=t}return was=o}
export const state=()=>R&&!R.left?{yaw:R.yaw,far:R.far,on:R.on,goal:R.goal,v:R.v}:null
// another version of the world takes over only when nothing is under way that it would not know of; again: whoever plays is put where the one before had them, and what they ride is taken up from there
export const busy=()=>!!(S.sits||S.lies||fly||T.aboard||S.on||R&&(R.left||R.on===false)),again=()=>{R=null;T.ride=null;fly=null;asked=-1;S.hero.hidden=false}
export const me=()=>{const h=S.hero;return R&&!R.left?[h.x,h.fy,h.z,R.yaw*360/TAU,Math.round(R.far),R.on===false?2:floats(R.e.o)?1:0]:[h.x,h.fy,h.z]}
export const DO={climb:()=>R&&!R.left&&R.on!==undefined&&climb(R,4),sink:()=>R&&!R.left&&R.on!==undefined&&climb(R,-4),down,sit,up:rise,put:putDown,throw:hurl}
