// What moves in the city, and putting it all on one screen of characters.
import {lay,widthOf,rowsOf,isFine} from './type.mjs'
import {zh} from './tongue.mjs'
import {TAU,clamp,mix,hash,noise,prims,hit,within,halls,rooms,flames,items} from './solid.mjs'
import {D,PARTS,partAt,people,roomAt,roomsBy,goneAt,views,cutsOf,around,TOP,attend,turned} from './world.mjs'
import {heightAt} from './melt.mjs'
import {drawPerson,drawBeast,HORSE,full,wipe,moment} from './sprite.mjs'
import {way,MOODS,R,U,V,FAR,dot,FLAT,LOW,look,turn,ground,scr} from './view.mjs'
import {draw,took} from './eye.mjs'
import {keep,Strewn} from './near.mjs'
import {floorAt,stepTo,nearFree} from './nav.mjs'
export const S={cw:.043,mood:0,t:0,cam:null,cut:-1,hero:null,title:'',names:true,turning:0,near:true,patience:1e9,lead:''}
export const cast=people.map((p,i)=>{const y=p.y??heightAt(p.x,p.z);return{...p,at0:p,t:p.c,x:p.x,y,fy:y,z:p.z,home:[p.x,p.z],set:false,seen:-9,was:null,yaw:Math.floor(hash(i)*12)/12*TAU,v:0,ph:hash(i,2),wait:hash(i,3)*6,to:null,name:p.name||(p.c==='@'?'你':'')}})
const h0=S.hero=cast.find(e=>e.t==='@')||cast[cast.push({t:'@',c:'@',name:'你',home:[0,0],yaw:0,v:0,ph:0,wait:0,to:null,x:0,z:0,y:0,fy:0})-1];h0.mounted=!!h0.mount;h0.yaw=.8
// somebody comes to stand where they can when they are first looked at or walked up to: only then the ground there is worked out. was: where they stood in the version before this one
export function settle(e){if(e.set)return;e.set=true;const p=e.at0||e,y=p.y??floorAt(p.x,p.z,0),f=nearFree(p.x,p.z,y,4)||[p.x,floorAt(p.x,p.z,p.y||0),p.z];e.home=[f[0],f[2]];Object.assign(e,{x:f[0],y:f[1],fy:f[1],z:f[2]});const c=e.was;if(!c)return;const g=stepTo(c[1],c[2],c[3])!==null?[c[1],c[3],c[2]]:nearFree(c[1],c[2],c[3],8)||nearFree(c[1],c[2],floorAt(c[1],c[2],0),14);if(g)Object.assign(e,{x:g[0],y:g[1],fy:g[1],z:g[2],yaw:c[4]})}
settle(h0)
// where one can always go back to: where whoever plays begins in the region a spot lies in, or as near as can be to its middle; in the first, S.start (stage.mjs)
export const startOf=(x,z)=>{const p=partAt(x,z);if(p===PARTS[0])return S.start;const[a,b]=p.start||p.at;return p.from??=nearFree(a,b,floorAt(a,b,0),12)||(p.start?[a,floorAt(a,b,0),b]:S.start)}
// whoever plays has no name but what the interface calls them
export const called=e=>e.name==='你'?zh('你'):e.name
export const steed={t:'H',x:0,z:0,y:0,yaw:0,v:0,ph:0,gone:true,name:''} // the horse when it waits alone
const swing=(a,b,t)=>{let d=(b-a)%TAU;if(d>Math.PI)d-=TAU;if(d<-Math.PI)d+=TAU;return a+d*t}
// whoever plays: off at once, a moment to stop, along whatever stands in the way. What goes away from the eye looks half as fast as what goes across: it is let go a little faster
const PACE={foot:[2.4,4.8],horse:[3.6,7]},SIDES=[0,.35,.7,1.05,1.35];function walked(h,dt,dir,run,stand){const v=h.vel??=[0,0],l=Math.hypot(...dir),on=l>0;let wx=0,wz=0;if(on){const[x,z]=ground(dir[0]/l,dir[1]/l),s=PACE[h.mounted?'horse':'foot'][run?1:0]*(1+.22*Math.abs(dir[1]/l));wx=x*s;wz=z*s;if(!h.v&&!(h.still>S.t))h.ph=.14}
  const k=1-Math.exp(-dt*(h.mounted?7:on?17:22));v[0]+=(wx-v[0])*k;v[1]+=(wz-v[1])*k;let sp=Math.hypot(...v);if(!on&&sp<.35)v[0]=v[1]=sp=0
  let moved=0;if(sp){const n=Math.max(1,Math.ceil(sp*dt/.1)),d=sp*dt/n,a=Math.atan2(v[0],v[1]);for(let i=0;i<n;i++){let went=false;for(const t of SIDES){for(const s of t?[h.lee||1,-(h.lee||1)]:[1]){const b=a+t*s,m=d*(t?Math.max(.35,Math.cos(t)):1),x=h.x+Math.sin(b)*m,z=h.z+Math.cos(b)*m,q=stand(x,z);if(q===null)continue;h.x=x;h.z=z;h.fy=q;moved+=m;if(t)h.lee=s;went=true;break}if(went)break}if(!went){v[0]=v[1]=0;break}}}
  if(on)h.yaw=swing(h.yaw,Math.atan2(wx,wz),1-Math.exp(-(h.mounted?9:24)*dt));h.trot=run&&moved>0;h.v=moved?moved/Math.max(dt,1e-3):0;if(moved)h.still=S.t+.07;h.ph+=moved/(h.mounted?(run?3.4:1.8):run?2.7:1.6);h.y=mix(h.y,h.fy,1-Math.exp(-15*dt))}
export function step(dt,dir,run){S.t+=dt;const h=S.hero
  for(const e of cast){if(e.life||e===h&&S.steer?.(dt,dir,run))continue;const stand=(x,z)=>{const q=stepTo(x,z,e.fy);return q!==null&&e===h&&S.bar?.(e.x,e.z,x,z,e.fy)?null:q};if(e!==h&&(!e.set||S.t-e.seen>2&&Math.hypot(e.x-h.x,e.z-h.z)>60))continue;let vx=0,vz=0,sp=0
    if(e===h){walked(h,dt,dir,run,stand);continue}
    if(e.to){const dx=e.to[0]-e.x,dz=e.to[1]-e.z,d=Math.hypot(dx,dz);if(d<.3)e.to=null;else{vx=dx/d;vz=dz/d;sp=1.1}}
    else if((e.wait-=dt)<0){e.wait=4+Math.random()*10;for(let k=0;k<12;k++){const a=Math.floor(Math.random()*12)/12*TAU,r=2+Math.random()*7,x=e.x+Math.sin(a)*r,z=e.z+Math.cos(a)*r;if(Math.hypot(x-e.home[0],z-e.home[1])>9)continue;let ok=true,py=e.fy;const n=Math.ceil(r/.2);for(let i=1;i<=n&&ok;i++){const u=mix(e.x,x,i/n),v=mix(e.z,z,i/n);const q=stepTo(u,v,py);ok=q!==null;if(ok)py=q}if(ok){e.to=[x,z];break}}}
    let moved=0;if(sp){const n=Math.max(1,Math.ceil(sp*dt/.12)),s=sp*dt/n;for(let i=0;i<n;i++){const x=e.x+vx*s,z=e.z+vz*s;let q=stand(x,z);if(q!==null){e.x=x;e.z=z;e.fy=q;moved+=s}else if(Math.abs(vx)>.2&&(q=stand(x,e.z))!==null){e.x=x;e.fy=q;moved+=s*.7}else if(Math.abs(vz)>.2&&(q=stand(e.x,z))!==null){e.z=z;e.fy=q;moved+=s*.7}}
      e.yaw=Math.atan2(vx,vz);if(!moved)e.to=null}
    e.v=moved?sp:0;e.ph+=moved/1.35;e.y=mix(e.y,e.fy,1-Math.exp(-12*dt))}
  const r=roomAt(h.x,h.fy,h.z);S.cut=r?r.v:-1;const cut=S.cut;S.room=r||null;let near='',best=14;if(r)near=halls[r.g-1].name+(r.name&&r.name!==halls[r.g-1].name?' · '+r.name:'');else for(const q of roomsBy(h.x,h.z)){const d=Math.hypot(h.x-q.x,h.z-q.z)-Math.max(q.hw,q.hd);if(d<best){best=d;near=halls[q.g-1].name}}S.title=near||partAt(h.x,h.z).title
  // the horse waits outside, and is mounted again on the way out
  if(h.mounted&&(cut>=0||h.pose==='lie')){h.mounted=false;Object.assign(steed,{x:h.bx??h.x,z:h.bz??h.z,yaw:Math.round(h.yaw/TAU*12)/12*TAU,gone:false});steed.y=floorAt(steed.x,steed.z,h.fy)}else if(!h.mounted&&!steed.gone&&cut<0&&h.pose!=='lie'&&Math.hypot(h.x-steed.x,h.z-steed.z)<2.2){h.mounted=true;steed.gone=true}
  if(cut<0&&h.mounted&&(h.bx===undefined||Math.hypot(h.x-h.bx,h.z-h.bz)>3.2)){h.bx=h.px;h.bz=h.pz;h.px=h.x;h.pz=h.z}}
// ---- the eye. It turns and draws nearer about whoever walks: they keep their place on the screen
export function aim(yaw,cw){const h=S.hero,[x,y]=S.cam?scr(h.x,h.y+1.1,h.z,S.cw):[0,0];if(yaw!==look.yaw)turn(yaw);S.cw=cw;if(S.cam){const[u,v]=scr(h.x,h.y+1.1,h.z,cw);S.cam=[S.cam[0]+u-x,S.cam[1]+v-y]}}
// it follows by whole characters, so that what stands still is always written the same; and whoever walks keeps their own character on the screen, so that the world goes by and they do not tremble.
// Where that is moves over a little while they walk: more is seen of where they go. When they stand nothing moves
const sum=(a,b)=>Math.abs(a[0]-b[0])+Math.abs(a[1]-b[1]);export function follow(cols,rows){const h=S.hero,[x,y]=scr(h.x,h.y,h.z,S.cw),low=.62-.3*(S.up||0),mid=[cols/2,rows*low+1.1*FLAT/(2*S.cw)],o=S.trail??={x,y,t:S.t,v:[0,0],off:mid},dt=clamp(S.t-o.t,0,.1),same=o.cw===S.cw&&o.yaw===look.yaw
  if(!S.cam||Math.hypot(x-o.x,y-o.y)>cols*.6&&same){S.cam=[Math.round(x-mid[0]),Math.round(y-mid[1])];o.off=[x-S.cam[0],y-S.cam[1]];o.v=[0,0]}else if(!o.cam||sum(o.cam,S.cam)>1e-6)o.off=[x-S.cam[0],y-S.cam[1]]
  if(same&&dt>0){const k=1-Math.exp(-dt*7);o.v=o.v.map((v,i)=>v+(((i?y-o.y:x-o.x)/dt)-v)*k)}else o.v=[0,0];const goes=Math.hypot(o.v[0],o.v[1]*2)*S.cw>.5,to=[mid[0]-clamp(o.v[0]*.3,-cols*.1,cols*.1),mid[1]-clamp(o.v[1]*.3,-rows*.08,rows*.08)],far=Math.abs(o.off[0]-mid[0])>cols*.16||Math.abs(o.off[1]-mid[1])>rows*.16
  if((goes||far)&&dt>0){const k=1-Math.exp(-dt*(far?3.5:2));o.off=o.off.map((v,i)=>v+(to[i]-v)*k)}
  S.cam=[x,y].map((p,i)=>{const f=S.cam[i]-Math.floor(S.cam[i]);return f+Math.round(p-f)-Math.round(o.off[i])});Object.assign(o,{x,y,t:S.t,cw:S.cw,yaw:look.yaw,cam:[...S.cam]})}
// ---- looking into a room: what is in the way sinks into the floor, and rises again when one has turned past it
const WHOLE=1e9,moving=new Map();let soon=false;let cuts=new Float32Array(0),to=new Uint8Array(0),cutFor='',left=-1
attend({grown:n=>{const a=new Float32Array(n).fill(WHOLE);a.set(cuts);cuts=a;to=new Uint8Array(n);cutFor='-'},go:({a,n})=>{cuts.fill(WHOLE,a,a+n);for(let i=a;i<a+n;i++)moving.delete(i)}})
function opened(dt){const v=S.cut,key=v<0?'':`${v} ${turned} ${(look.yaw*24).toFixed(0)} ${S.turning?'':look.yaw}`
  if(key!==cutFor){cutFor=key;if(v<0)to.fill(0);else{cutsOf(v,FLAT/LOW*look.c,FLAT/LOW*look.s,to);left=v}const y=left<0?0:views[left].y+.42;for(let i=0;i<to.length;i++){const p=prims[i],goal=to[i]===2?p.k>2?p.lb[1]:0:to[i]===1?p.k>2?Math.max(p.lb[1],y-p.oy):y-p.oy:WHOLE,m=moving.get(i);if((m?m.goal:cuts[i])===goal)continue;if(p.k===2||p.leaf||p.tilt){cuts[i]=goal;continue}moving.set(i,{goal,top:p.lb[4]})}}
  for(const[i,m]of moving){const end=Math.min(m.goal,m.top),now=Math.min(cuts[i],m.top),step=soon?WHOLE:Math.max(6,m.top*3)*dt;if(Math.abs(end-now)<=step){cuts[i]=m.goal;moving.delete(i)}else cuts[i]=now+Math.sign(end-now)*step}
  return v>=0||moving.size?cuts:null}
// (whoever is on what is taken away or cut lower than their feet, the storey over one's head, a roof, is not seen either, nor their name: they would hang in the air. Who is on the ground, flies, or is level with whoever plays - a gallery of a high hall, open from its floor up - is)
const hangs=e=>{const v=views[left];if(!v||e===S.hero||e.y<v.y+1.3||Math.abs(e.y-S.hero.fy)<.8||e.aboard?.includes(S.hero))return false;const r=S.cut>=0&&roomAt(e.x,e.y+.1,e.z);if(r&&r.g===v.g&&r.y>v.y+1.3)return true;if(heightAt(e.x,e.z)>e.y-.6)return false
  let on=false;for(const i of around(e.x,e.z,e.x,e.z,true)){const p=prims[i],y=p.bb[4];if(y<e.y-.6||y>e.y+.3||!within(p,e.x,y-.02,e.z,.05))continue;if(cuts[i]===WHOLE)return false;on=true}return on}
// ---- does something stand between the eye and whoever is walked with? Head, chest and knees are asked
let gap=0,hid=false,asked=-1;
// (another stage goes on from this one: what is open is open there at once, and the grain of things lies as it did)
export const opens=()=>[gap,hid,base],open=v=>{[gap,hid,base]=v;asked=S.t;soon=true}
function hidden(){const h=S.hero,HI=Math.max(80,(TOP-h.y)/LOW+2),X1=h.x-V[0]*HI,Z1=h.z-V[2]*HI,L=around(Math.min(h.x,X1),Math.min(h.z,Z1),Math.max(h.x,X1),Math.max(h.z,Z1),true);let n=0;for(const up of[1.6,1.1,.5]){const x=h.x,y=h.y+up,z=h.z;for(const id of L){const p=prims[id],b=p.bb;if(b[4]<=y||cuts[p.id]<=(p.k>2?p.lb[1]:0))continue;let lo=.5,hi=HI;for(let k=0,o=[x,y,z];k<3;k++){const a=(b[k]-o[k])/-V[k],c=(b[k+3]-o[k])/-V[k];if(Math.abs(V[k])<1e-6){if(o[k]<b[k]||o[k]>b[k+3])lo=1e9;continue}lo=Math.max(lo,Math.min(a,c));hi=Math.min(hi,Math.max(a,c))}if(lo>=hi)continue
      const M=p.M,X=x-V[0]*HI-p.ox,Y=y-V[1]*HI-p.oy,Z=z-V[2]*HI-p.oz,L=(r,a,b,c)=>M[r*3]*a+M[r*3+1]*b+M[r*3+2]*c;if(hit(p,L(0,X,Y,Z),L(1,X,Y,Z),L(2,X,Y,Z),L(0,...V),L(1,...V),L(2,...V),cuts[p.id])<HI-.5){n++;break}}}return n>1}
function opening(dt){const h=S.hero;if(S.t-asked>.12||S.t<asked){asked=S.t;hid=S.near&&hidden()}gap=hid&&S.near?Math.min(1,gap+dt*4):Math.max(0,gap-dt*4);const e=gap*gap*(3-2*gap);return[dot(R,h.x,h.y+1,h.z),dot(U,h.x,h.y+1,h.z),e,dot(V,h.x,h.y+1,h.z)+FAR-.75]}
// ---- how somebody is seen: one picture or several, each with its place; what has limbs (carts, machines) and who sits on it, one behind the other
// what is drawn with limbs and yet hides whoever and whatever is behind it, fire and rain too: a house somebody of here builds, an airship, a train (it is so long that who stands behind one end of it is nearer than its middle)
const solid_=e=>e.o?.sort==='site'||e.o?.goes==='rail'||e.o?.goes==='air'&&e.size>9
const lookOf=(e,t)=>{if(e.seen_)return e.seen_(t);const hero=e===S.hero,dir=way(e,e.yaw),go=e.v>0||e.still>t,o={e,go,ph:e.ph,run:hero?e.trot:e.v>2.9,pose:e.pose,since:e.since,t:t+(e.seed||0)};if(e.t==='H'||e.mounted)return[{art:drawBeast(HORSE,dir,{...o,rider:e.mounted?'@':null,saddle:true}),x:e.x,y:e.y,z:e.z}];return e.draw?[{limbs:e.draw(t),x:e.x,y:e.y,z:e.z,solid:solid_(e)}]:[{art:drawPerson(e.t,dir,o),x:e.x,y:e.y,z:e.z}]}
// (when the sheet is full it is begun anew; nobody is left out for that)
function figures(near,t){moment();for(let again=0;;again++){if(full())wipe();const L=[];let short=false;for(let i=0;i<near.length;i++){const e=near[i],hero=e===S.hero||!!e.aboard?.includes(S.hero);for(const f of lookOf(e,t)){if(!f.limbs&&!f.art){short=true;continue}f.yaw??=e.yaw;f.hero=hero;f.of=i+1;L.push(f)}}if(!short||again)return L;wipe()}}
// ---- one picture
let P=new Uint32Array(0),Qb=new Uint32Array(0),dep=new Float32Array(0),who=new Uint32Array(0),base=[0,0];const FLAMES=new Strewn(flames),GLOWS=new Strewn(items.filter(i=>i.t==='glow')),JETS=new Strewn(items.filter(i=>i.t==='jet'));export const GLY=D.glyphs||{};const LICK=".'`^\"*%&#"
export function frame(cols,rows,dt){const n=cols*rows;if(P.length!==n){P=new Uint32Array(n);Qb=new Uint32Array(n);who=new Uint32Array(n);dep=new Float32Array(n)}const M=typeof S.mood==='number'?MOODS[S.mood]:S.mood,[ax,ay]=S.cam,t=S.t,cw=S.cw,beat=Math.floor(t*6)/6,flick=1+.1*(noise(beat*2.6,3)-.5)*2,at=p=>{const[x,y]=scr(...p,cw);return[x-ax,y-ay]},into=(x,y,m)=>x>-m&&x<cols+m&&y>-m&&y<rows+m;S.fires?.()
  keep({cols,rows,cam:S.cam,cw,sun:M.sun,patience:S.patience,took})
  if(S.turning)base=[ax-Math.floor(ax),ay-Math.floor(ay)]
  // people, the farther first: the card draws them with the world, in the same light
  const far=e=>V[0]*e.x+V[1]*e.y+V[2]*e.z+(solid_(e)?1e6:0),here=(e,k)=>{const[x,y]=at([e.x,e.y,e.z]);if(e.size)k+=e.size/cw;return x>-60-k&&x<cols+60+k&&y>-20-k&&y<rows+50+k},t0=performance.now();if(cw<.45)for(const e of cast)if(!e.hidden&&here(e,e.set?0:4/cw)){e.seen=t;if(!e.set&&performance.now()-t0<=S.patience)settle(e)}
  const cut=opened(dt),near=(cw<.45?cast:cast.filter(e=>e===S.hero||e.size>cw*9)).concat(steed.gone?[]:[steed]).filter(e=>!e.hidden&&here(e,0)&&!(cut&&hangs(e))).sort((a,b)=>far(b)-far(a));soon=false
  const people=figures(near,t),o=draw({cols,rows,cam:S.cam,key:[Math.round(ax-base[0]),Math.round(ay-base[1])],cw,mood:S.mood,t,flick,turning:S.turning,own:S.cut<0?1e6:views[S.cut].g,cuts:cut,gap:opening(dt),patience:S.patience,people}),F=new Float32Array(o.buffer),count=new Uint32Array(near.length+1)
  for(let i=0,k=0;i<n;i++,k+=4){P[i]=o[k];Qb[i]=o[k+1];dep[i]=F[k+2];const f=o[k+3],w=who[i]=f&&people[f-1].of;if(w)count[w]++}
  // fire, and the light around it
  const more=(v,r,g,b)=>((v&0xff000000)|(Math.min(252,(v>>16&255)+r)&252)<<16|(Math.min(252,(v>>8&255)+g)&252)<<8|Math.min(252,(v&255)+b)&252)>>>0
  const halo=(p,s,[r,g,b])=>{const[x,y]=at(p),R=s/cw;for(let v=Math.max(0,Math.floor(y-R/2));v<=y+R/2&&v<rows;v++)for(let u=Math.max(0,Math.floor(x-R));u<=x+R&&u<cols;u++){const d=Math.hypot(u+.5-x,(v+.5-y)*2)/R;if(d>1)continue;const w=(1-d)**3*M.fire*54*flick,q=v*cols+u;P[q]=more(P[q],w*r*1.6,w*g*1.6,w*b*1.6);Qb[q]=more(Qb[q],w*r,w*g,w*b)}}
  const hid=(p,x,y,e)=>{const X=Math.floor(x),Y=Math.floor(y);return X>=0&&X<cols&&Y>=0&&Y<rows&&dep[Y*cols+X]<V[0]*p[0]+V[1]*p[1]+V[2]*p[2]+FAR-e}
  for(const it of GLOWS.seen(S.cam,cols,rows,cw,30))if(!goneAt(it,S.cut)){const[x,y]=at(it.p);if(into(x,y,30)&&!hid(it.p,x,y,.7))halo(it.p,1.3,[1,.66,.36])}
  for(const f of FLAMES.seen(S.cam,cols,rows,cw,40)){if(f.off||goneAt(f,S.cut))continue;const[x,y]=at(f.p);if(!into(x,y,40)||hid([f.p[0],f.p[1]+.25*f.s,f.p[2]],x,y-.25*f.s/(2*cw),.9))continue;halo(f.p,2.4*f.s,[1,.5,.18]);const X=Math.floor(x),Y=Math.floor(y),H=1.15*f.s/(2*cw),W=.30*f.s/cw,id=f.p[0]*7|0
    for(let j=-1;j<=H*1.5;j++)for(let i=-Math.ceil(W*1.3);i<=W*1.3;i++){const u=X+i,v=Y-j;if(u<0||v<0||u>=cols||v>=rows)continue;const h=j/H,wx=i*cw,wy=j*2*cw,s1=noise(wx*5+id+Math.sin(t*1.7)*.2,wy*2.6-t*3.6),s2=noise(wx*12-id,wy*6-t*6.4),lean=(noise(wy*1.7-t*1.9,id)-.5)*h*W*1.5,e=Math.abs(i-lean)/(W*(1.05-.55*h)),k=1.12-e*.95-h*.72+(s1-.5)*1.15+(s2-.5)*.55;if(k<.1)continue;const z=clamp(k,0,1),q=v*cols+u,R=clamp(z*2.3,0,1)*250,G=clamp(z*1.45-.16,0,1)*235,B=clamp(z*1.5-.85,0,1)*190;P[q]=(LICK.charCodeAt(Math.min(8,z*9.5|0))<<24|(R&252)<<16|(G&252)<<8|B&252)>>>0;const b=z*z*.55,o=Qb[q];Qb[q]=((Math.max(R*b,o>>16&255)&252)<<16|(Math.max(G*b*.7,o>>8&255)&252)<<8|(Math.max(B*b*.5,o&255)&252))>>>0}
    for(let i=0;i<7;i++){const a=(t*.33+hash(id,i))%1,u=Math.floor(x+(Math.sin(t*1.3+i*2+id)*.35*a+(hash(i,id)-.5)*.2)/cw),v=Math.floor(y-H*.8-a*2.4/(2*cw));if(u<0||v<0||u>=cols||v>=rows)continue;P[v*cols+u]=(46<<24|252<<16|(Math.round(180*(1-a))&252)<<8|32)>>>0}}
  for(const it of JETS.seen(S.cam,cols,rows,cw,60))if(into(...at(it.p),60))for(let i=0;i<520;i++){const a=(t*.62+hash(i))%1,w=hash(i,2)*TAU,r=a*(.5+hash(i,3)*1.5),[x,y]=at([it.p[0]+Math.sin(w)*r,it.p[1]+Math.sin(a*2.6)*1.25-a*a*2.3,it.p[2]+Math.cos(w)*r]),u=Math.floor(x),v=Math.floor(y);if(u<0||v<0||u>=cols||v>=rows)continue;const g=(70+130*hash(i,7))*(.45+M.amb[1]+M.col[1]*.3)|0;P[v*cols+u]=("'.,:".charCodeAt(i&3)<<24|(Math.min(250,g*.86)&252)<<16|(Math.min(250,g)&252)<<8|Math.min(250,g*1.04)&252)>>>0}
  S.air?.(P,Qb,cols,rows,dep)
  // names under the feet, small letters on a light shadow
  const labels=[],had=[];if(S.names)near.forEach((e,i)=>{const hero=e===S.hero,[x,y]=at([e.x,e.y,e.z]);if(e.name&&(hero||count[i+1]>(e.o?.sort==='animal'&&e.o.high<.5?150:40)&&Math.hypot(e.x-S.hero.x,e.z-S.hero.z)<9))labels.push([called(e),Math.round(x),Math.round(y)+Math.ceil(.2/cw),hero])})
  if(isFine()&&labels.length>6){const[X,Y]=at([S.hero.x,S.hero.y,S.hero.z]),d=l=>l[3]?-1:Math.hypot(l[1]-X,(l[2]-Y)*2);labels.sort((a,b)=>d(a)-d(b)).splice(6)}
  labels.sort((a,b)=>b[3]-a[3]||a[2]-b[2]);for(let[w,x,y,hero]of labels){const W=widthOf(GLY,w),y0=y;for(let k=0;k<6;k++)for(const[a,b,c]of had)if(Math.abs(a-x)<(W+c)/2+2&&Math.abs(b-y)<rowsOf()+1)y=b+rowsOf()+1;if(isFine()&&!hero&&(y-y0>rowsOf()*2.6||y>rows-Math.max(rowsOf()*5,(S.pad||0)+rowsOf()+2)))continue;had.push([x,y,W]);lay(P,Qb,cols,rows,GLY,w,x-(W>>1),y,hero?0xe8dcb8:0xa9b6b4,{shade:.42,skip:q=>who[q]})}
  S.over?.(P,Qb,cols,rows,near);S.last={cols,rows,cam:[...S.cam],cw,dep,who,near}
  return{P,Q:Qb,cols,rows}}
