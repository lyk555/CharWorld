// The words a world is written in. Metres and degrees; x to the right, y up, z toward the front. guide/guide.md explains them to the writer.
import * as s from './solid.mjs'
const {PI,TAU,hash,noise,here,W,mark}=s
const num=(v,d)=>v===undefined?d:+v
const glow=(o,d)=>{const c=o.light;if(c===undefined)return d;if(typeof c==='number'&&Number.isFinite(c)&&d)return d.map(v=>v*c);if(!Array.isArray(c)||c.length!==3||!c.every(Number.isFinite))throw new Error(`light is a colour [r,g,b]; how far it shines is r (got light: ${JSON.stringify(c)})`);return c}
// options every solid takes: turn, tiltX, tiltZ (degrees), color, tint, floor, soft, open (openings)
const opt=(o={})=>{const q={...o};if(o.turn||o.tiltX||o.tiltZ){let R=s.rotY((o.turn||0)*PI/180);if(o.tiltX)R=s.mulR(s.rotX(o.tiltX*PI/180),R);if(o.tiltZ)R=s.mulR(s.rotZ(o.tiltZ*PI/180),R);q.R=R}delete q.turn;delete q.tiltX;delete q.tiltZ;if(o.color)q.c=o.color;delete q.color;if(o.open)q.holes=o.open;delete q.open;if(o.sides)q.f=o.sides;for(const k of['square','flat','closed','sharp'])delete q[k];delete q.sides;if(o.ends)q.m2=o.ends;delete q.ends;return q}
export const box=(x,y,z,w,h,d,m,o)=>{s.box(x,y,z,w,h,d,m,opt(o))}
export const taper=(x,y,z,w,h,d,w2,d2,m,o)=>{s.taper(x,y,z,w,h,d,w2,d2,m,opt(o))}
export const gable=(x,y,z,w,h,d,m,o)=>{s.gable(x,y,z,w,h,d,m,opt(o))}
export const lean=(x,y,z,w,hLeft,hRight,d,m,o)=>{s.lean(x,y,z,w,hLeft,hRight,d,m,opt(o))}
export const cone=(x,y,z,r0,r1,h,m,o)=>{s.cone(x,y,z,r0,r1,h,m,opt(o))}
export const dome=(x,y,z,r,h,m,o)=>{s.dome(x,y,z,r,h,m,opt(o))}
export const ball=(x,y,z,r,h,m,o)=>{s.ball(x,y,z,r,h,m,opt(o))}
// melted into one: whatever solids are written inside flow into each other; carve takes away
export const melt=(o,fn)=>{if(typeof o==='function')[o,fn]=[{},o];if(typeof fn!=='function')throw new Error('melt({k,rough,…}, ()=>{ … })');s.melt(o||{},fn)}
export const carve=s.carve
// something drawn along a line: a pipe, a root, a rib, a horn, an arch, a road through the air
export function tube(P,r,m,o={}){if(!Array.isArray(P)||P.length<2||!P.every(p=>Array.isArray(p)&&p.length>=3&&p.every(Number.isFinite)))throw new Error('tube([[x,y,z],[x,y,z,r],…], r, m): two points or more, each three numbers, and the thickness there if it is not r');r=num(r,.3);const n=P.length,Q=P.map(p=>[p[0],p[1],p[2],p[3]??r]),at=i=>o.closed?Q[(i+n)%n]:Q[Math.max(0,Math.min(n-1,i))],L=[]
  for(let i=0;i<(o.closed?n:n-1);i++){const[a,b,c,d]=[at(i-1),at(i),at(i+1),at(i+2)],len=Math.hypot(c[0]-b[0],c[1]-b[1],c[2]-b[2]),k=o.sharp||n===2&&!o.closed?1:Math.max(2,Math.min(14,Math.ceil(len/Math.max(.35,Math.min(b[3],c[3])*.8))));for(let j=0;j<k;j++){const t=j/k;L.push([0,1,2,3].map(q=>{const v=k===1?b[q]:.5*(2*b[q]+(c[q]-a[q])*t+(2*a[q]-5*b[q]+4*c[q]-d[q])*t*t+(3*b[q]-a[q]-3*c[q]+d[q])*t*t*t);return q===3?Math.max(.02,v):v}))}}
  L.push(o.closed?L[0]:Q[n-1]);{const T=[L[0]];let a=0;for(let i=2;i<L.length;i++){const u=L[a],v=L[i];let far=false;for(let j=a+1;j<i&&!far;j++){const p=L[j],d=[v[0]-u[0],v[1]-u[1],v[2]-u[2]],l=d[0]**2+d[1]**2+d[2]**2||1e-9,t=Math.max(0,Math.min(1,((p[0]-u[0])*d[0]+(p[1]-u[1])*d[1]+(p[2]-u[2])*d[2])/l)),e=Math.hypot(p[0]-u[0]-d[0]*t,p[1]-u[1]-d[1]*t,p[2]-u[2]-d[2]*t),w=u[3]+(v[3]-u[3])*t;far=e>.012+w*(o.square?.03:.06)||Math.abs(p[3]-w)>.01+w*.05}if(far){T.push(L[i-1]);a=i-1}}T.push(L[L.length-1]);L.length=0;L.push(...T)}const go=()=>s.lineOf(()=>{if(!o.square){for(let i=1;i<L.length;i++)s.stretch(L[i-1],L[i],L[i-1][3],L[i][3],o.flat||1,m,opt(o)).put();return}
    const T=o.square===true?.3:+o.square;for(let i=1;i<L.length;i++){const a=L[i-1],b=L[i],q=s.stretch(a,b,a[3],b[3],1,m),e=w=>{const c=L[w];if(!c)return 0;const[u,v]=w<i?[c,a]:[b,c],l=Math.hypot(v[0]-u[0],v[1]-u[1],v[2]-u[2])||1,f=((v[0]-u[0])*q.R[3]+(v[1]-u[1])*q.R[4]+(v[2]-u[2])*q.R[5])/l;return q.r*Math.min(1,Math.sqrt(Math.max(0,(1-f)/(1+f))))+.03},e0=e(i-2),e1=e(i+1),Y=[q.R[3],q.R[4],q.R[5]],up=q.R[7]<0?1:-1
      s.box(a[0]-Y[0]*e0+up*q.R[6]*T/2,a[1]-Y[1]*e0-T/2*Math.abs(q.R[7]),a[2]-Y[2]*e0+up*q.R[8]*T/2,q.r*2,q.h+e0+e1,T,m,{...opt(o),R:q.R})}});s.melt({k:0,floor:!!o.floor,soft:o.soft},go)}
export const leaves=(x,y,z,r,h,o={})=>{s.ball(x,y,z,r,h,'leaf',{leaf:o.thin??.22,soft:true,c:o.color})}
// ---- openings: u along the wall from its middle, v above its foot
const SH={rect:'|',round:'n',pointed:'^',circle:'o'}
export const gap=(u,v,w,h,o={})=>({k:SH[o.shape]||'|',u,v,w:o.shape==='circle'?w/2:w,h,deep:9,m:null,...(o.side?{side:o.side}:{})})
export const win=(u,v,w,h,o={})=>({k:SH[o.shape]||'|',u,v,w:o.shape==='circle'?w/2:w,h,deep:o.deep??.18,m:o.m||'warm',...(o.side?{side:o.side}:{})})
export const door=(u=0,w=1.1,h=2.1,o={})=>({...gap(u,0,w,h,o),door:true,leaf:o.leaf===false?null:o.leaf||'door',to:o.to})
// ---- a room: floor, four walls with their openings, and what is inside, written with the floor at y 0
export function shell(w,d,h,o={},inside){const y=num(o.y,.3),t=num(o.t,.35),m=o.m||'stone';here(num(o.x,0),y,num(o.z,0),num(o.turn,0),()=>{
  if(o.floor!==false)slab(0,0,0,w+(o.sill??.2),d+(o.sill??.2),{m:o.floor||'planks',hole:o.hole,thick:Math.min(.3,Math.max(.12,o.thick??.3))})
  const side=(k,X,Z,ww,dd,ax,sg)=>{let q=o[k];if(q===false)return;q=(q||[]).filter(Boolean).map(e=>({...e,...(ax?{ax:1}:{})}));const mm=o[k+'M']||m;s.box(X,0,Z,ww,h,dd,mm,q.length?{holes:q.map(({door,leaf,to,...e})=>e)}:{})
    for(const e of q)if(e.door||e.k!=='o'&&!e.m&&e.v<=.05&&e.w>=.8&&e.h>=1.8){const T=ax?(sg>0?90:270):(sg>0?0:180),L=ax?d:w,wall=(ax?w:d)/2;here(0,0,0,T,()=>{const u=ax?(sg>0?-e.u:e.u):(sg>0?e.u:-e.u);if(e.leaf)s.box(u-e.w/2+.05,.02,wall-t-e.w/2+.02,.07,e.h*.97,e.w-.04,e.leaf,{soft:true});mark(e.door?'door':'way',u,0,wall-t/2,0,{w:e.w,out:W(u,0,wall+.9).map(v=>+v.toFixed(2)),in:W(u,0,wall-t-.8).map(v=>+v.toFixed(2)),...(e.to?{to:e.to}:{})})})}}
  side('front',0,d/2-t/2,w,t,0,1);side('back',0,-d/2+t/2,w,t,0,-1);side('left',-w/2+t/2,0,t,d-2*t,1,-1);side('right',w/2-t/2,0,t,d-2*t,1,1)
  s.room(o.name,-w/2+t,-d/2+t,w/2-t,d/2-t,0,h);if(inside)inside()})}
export function slab(x,y,z,w,d,o={}){const T=o.thick??.3,m=o.m||'planks',q=(a,b,c,e)=>{if(c-a>.05&&e-b>.05)s.box((a+c)/2,y-T,(b+e)/2,c-a,T,e-b,m,{floor:true})},x0=x-w/2,x1=x+w/2,z0=z-d/2,z1=z+d/2;if(!o.hole)return q(x0,z0,x1,z1);const[a,b,c,e]=[Math.min(o.hole[0],o.hole[2]),Math.min(o.hole[1],o.hole[3]),Math.max(o.hole[0],o.hole[2]),Math.max(o.hole[1],o.hole[3])];q(x0,z0,x1,b);q(x0,e,x1,z1);q(x0,b,a,e);q(c,b,x1,e)}
export const area=(name,x0,z0,x1,z1,o={})=>{s.room(name,x0,z0,x1,z1,o.y||0,o.h||3)}
export function stairs(x,z,o={}){const a=o.from||0,b=o.to,n=Math.max(1,Math.ceil((b-a)/.22)),r=(b-a)/n,run=o.run||.27,w=o.w||1;if(!(b>a))throw new Error('stairs need `to` higher than `from`');here(x,a,z,o.turn||0,()=>{for(let i=0;i<n;i++){const T=o.solid?r*(i+1):Math.min(r*(i+1),.32);s.box(0,r*(i+1)-T,-(i+.5)*run,w,T,run+.02,o.m||'wood',{floor:true})}mark('stairs',0,0,.3,0,{up:+(b-a).toFixed(2),long:+(n*run).toFixed(2)})})}
export function roof(w,d,h,o={}){const y=o.y||0,v=o.over??.5,m=o.m||'clay',k=o.kind||'gable';here(o.x||0,y,o.z||0,(o.turn||0)+(o.along==='x'?90:0),()=>{const[a,b]=o.along==='x'?[d,w]:[w,d];
  if(k==='gable')s.gable(0,0,0,a+2*v,h,b+2*v,m,{m2:o.ends});else if(k==='hip')s.taper(0,0,0,a+2*v,h,b+2*v,Math.max(.1,(o.top?.[0]??.1)),Math.max(.1,o.top?.[1]??Math.max(.1,b-a)),m);else if(k==='cone')s.cone(0,0,0,a/2+v,.05,h,m,{f:o.sides});else if(k==='lean')s.lean(0,0,0,a+2*v,h,.15,b+2*v,m);else throw new Error('roof kind: gable, hip, cone or lean')})}
export const fence=(x0,z0,x1,z1,o={})=>{const L=Math.hypot(x1-x0,z1-z0),n=Math.max(1,Math.round(L/(o.gap||1.8))),h=o.h||1,m=o.m||'wood',a=Math.atan2(-(z1-z0),x1-x0)*180/PI;for(let i=0;i<=n;i++)s.box(x0+(x1-x0)*i/n,0,z0+(z1-z0)*i/n,.14,h,.14,m,{});here((x0+x1)/2,0,(z0+z1)/2,a,()=>{for(const q of[.4,.8])s.box(0,h*q,0,L,.1,.07,m,{})})}
// ---- things of a house; each says what it is for, so that people can use it
const put=(x,z,o,fn)=>here(x,o?.y||0,z,o?.turn||0,fn)
export const bed=(x,z,o={})=>put(x,z,o,()=>{const w=o.w||1.1,l=2,m=o.m||'wood';s.box(0,0,0,w,.34,l,m,{});s.box(0,.34,.02,w-.08,.16,l-.1,'x',{c:o.color||[.45,.2,.18]});s.box(0,.5,-l/2+.3,w-.2,.1,.4,'x',{c:[.75,.72,.64]});s.box(0,0,-l/2+.04,w,.95,.08,m,{});mark('bed',0,.5,0,0,{w})})
export const table=(x,z,o={})=>put(x,z,o,()=>{const w=o.w||1.4,d=o.d||.8,h=o.h||.76,m=o.m||'wood';if(o.round)s.cone(0,h-.07,0,w/2,w/2,.07,m,{});else s.box(0,h-.07,0,w,.07,d,m,{});if(o.round)s.cone(0,0,0,.1,.08,h-.07,m,{});else for(const a of[-1,1])for(const b of[-1,1])s.box(a*(w/2-.08),0,b*(d/2-.08),.09,h-.07,.09,m,{});mark('table',0,h,0)})
export const bench=(x,z,o={})=>put(x,z,o,()=>{const w=o.w||1.4,m=o.m||'wood';s.loose('bench',()=>{s.box(0,.38,0,w,.07,.34,m,{});for(const a of[-1,1])s.box(a*(w/2-.12),0,0,.09,.38,.3,m,{});if(o.back)s.box(0,.45,-.15,w,.45,.05,m,{})});for(let i=0,n=Math.max(1,Math.floor(w/.65));i<n;i++)mark('seat',((i+.5)/n-.5)*w,.45,0)})
export const stool=(x,z,o={})=>put(x,z,o,()=>{s.loose('stool',()=>{s.cone(0,0,0,.17,.19,.45,o.m||'wood',{})});mark('seat',0,.45,0)})
export const chair=(x,z,o={})=>put(x,z,o,()=>{s.loose('chair',()=>{const m=o.m||'wood';s.box(0,.4,0,.46,.06,.44,m,{});for(const a of[-1,1])for(const b of[-1,1])s.box(a*.19,0,b*.18,.06,.4,.06,m,{});s.box(0,.46,-.2,.46,.55,.05,m,{})});mark('seat',0,.46,0)})
export const counter=(x,z,o={})=>put(x,z,o,()=>{const w=o.w||2.2,m=o.m||'wood';s.box(0,0,0,w,.95,.5,m,{});s.box(0,.95,0,w+.12,.07,.64,o.top||m,{});mark('counter',0,0,-.75,0,{w})})
export const shelf=(x,z,o={})=>put(x,z,o,()=>{const w=o.w||1.6,h=o.h||1.9,m=o.m||'wood',n=Math.max(2,Math.round(h/.5));for(const a of[-1,1])s.box(a*(w/2-.03),0,0,.06,h,.34,m,{});s.box(0,0,-.16,w,h,.04,m,{});for(let i=0;i<n;i++){const y=.1+i*(h-.12)/(n-1||1);s.box(0,y,0,w-.1,.04,.32,m,{});if(i<n-1&&o.goods!==false)for(let q=0,k=Math.floor(w/.26);q<k;q++){const e=hash(q*7+i,Math.round(x*9),Math.round(z*9));if(e>.25)s.box((q+.5)/k*(w-.2)-(w-.2)/2,y+.04,.03,.13+e*.07,.12+e*.18,.16,'x',{c:(o.goods||[[.5,.3,.2],[.35,.38,.3],[.6,.52,.36],[.3,.3,.4]])[Math.floor(e*97)%(o.goods?.length||4)]})}}mark('shelf',0,0,.6,0,{w})})
export const barrel=(x,z,o={})=>put(x,z,o,()=>{s.loose('barrel',()=>{const k=o.size||1;s.cone(0,0,0,.27*k,.33*k,.45*k,o.m||'wood',{});s.cone(0,.45*k,0,.33*k,.27*k,.45*k,o.m||'wood',{})});mark('store',0,0,0)})
export const crate=(x,z,o={})=>put(x,z,o,()=>{s.loose('crate',()=>{const k=o.size||.7;s.box(0,0,0,k,k*.85,k,o.m||'wood',{});if(o.color)s.box(0,k*.85,0,k*.8,.1,k*.8,'x',{c:o.color})});mark('store',0,0,0)})
export const sack=(x,z,o={})=>put(x,z,o,()=>{s.loose('sack',()=>{s.ball(0,.3,0,.3,.36,'x',{c:o.color||[.55,.47,.33]})});mark('store',0,0,0)})
// small things, to be stood on a table or a floor (y) and taken up: each is one thing
const small=(kind,m,fn)=>(x,z,o={})=>put(x,z,o,()=>s.loose(kind,()=>fn(o.color?'x':o.m||m,o.color?{c:o.color}:{})))
export const mug=small('mug','wood',(m,c)=>{s.cone(0,0,0,.05,.055,.13,m,c);s.box(.075,.03,0,.03,.07,.02,m,c)}),cup=small('cup','clay',(m,c)=>s.cone(0,0,0,.03,.045,.08,m,c)),bowl=small('bowl','clay',(m,c)=>s.cone(0,0,0,.05,.1,.07,m,c)),plate=small('plate','clay',(m,c)=>s.cone(0,0,0,.08,.13,.025,m,c)),
  bottle=small('bottle','x',(m,c)=>{const q=c.c?c:{c:[.14,.26,.18]};s.cone(0,0,0,.045,.045,.17,'x',q);s.cone(0,.17,0,.045,.016,.05,'x',q);s.cone(0,.22,0,.016,.016,.07,'x',q)}),jug=small('jug','clay',(m,c)=>{s.cone(0,0,0,.07,.12,.14,m,c);s.cone(0,.14,0,.12,.06,.1,m,c);s.cone(0,.24,0,.05,.065,.05,m,c)}),pot=small('pot','iron',(m,c)=>{s.cone(0,0,0,.12,.17,.2,m,c);for(const a of[-1,1])s.box(a*.19,.14,0,.05,.03,.08,m,c)}),
  basket=small('basket','x',(m,c)=>{const q=c.c?c:{c:[.5,.39,.22]};s.cone(0,0,0,.17,.24,.24,'x',{...q,folds:14});s.cone(0,.2,0,.25,.25,.04,'x',q)}),bucket=small('bucket','wood',(m,c)=>{s.cone(0,0,0,.13,.17,.3,m,c);s.cone(0,.2,0,.172,.172,.03,'iron',{})}),tool=small('tool','wood',(m,c)=>{s.box(0,0,0,.035,.035,.34,m,c);s.box(0,0,.16,.16,.06,.05,'iron',{})}),book=small('book','x',(m,c)=>{const q=c.c?c:{c:[.34,.12,.1]};s.box(0,0,0,.17,.05,.24,'x',q);s.box(.008,.008,0,.165,.034,.225,'x',{c:[.75,.71,.6]})})
export const hearth=(x,z,o={})=>put(x,z,o,()=>{const w=o.w||1.7,m=o.m||'stone',d=.8;s.box(0,0,0,w,1.5,d,m,{holes:[{k:'|',u:0,v:.1,w:w*.6,h:.95,deep:.55,m:'dark',side:1}]});s.box(0,1.5,0,w+.2,.12,d+.15,'dressed',{});s.taper(0,1.62,-.08,w*.9,1.1,d*.8,.7,.6,m,{});if(o.chimney)s.box(0,2.6,-.08,.7,Math.max(.2,o.chimney-2.6),.62,m,{});s.box(0,.1,.2,w*.4,.12,.18,'bark',{soft:true});s.flame(0,.28,.3,.45);s.light(0,1,1.1,[1.35,.86,.48],8,{f:1});mark('hearth',0,0,.95)})
export const candle=(x,y,z,o={})=>{for(let i=0,n=o.n||1;i<n;i++)s.cone(x+(i-(n-1)/2)*.24,y,z,.045,.045,.26+.1*(i%2),'candle',{soft:true});s.light(x,y+.6,z,[1,.72,.42],o.r||6,{f:1})}
export const lantern=(x,y,z,o={})=>{const k=o.size||1,c=glow(o,[1.2,.93,.62]);s.box(x,y,z,.26*k,.36*k,.26*k,o.m||'lamp',{soft:true});s.taper(x,y+.36*k,z,.34*k,.12*k,.34*k,.08,.08,'iron',{soft:true});s.light(x,y-.1,z,c,o.r||9)
  s.items.push({t:'glow',g:s.halls.length,p:W(x,y+.2,z)})}
export const lamppost=(x,z,o={})=>put(x,z,o,()=>{const h=o.h||3;s.cone(0,0,0,.2,.1,.45,o.m||'iron',{});s.cone(0,.45,0,.07,.06,h-.5,o.m||'iron',{});lantern(0,h,0,{size:1.4,r:o.r||10,light:o.light})})
export const brazier=(x,z,o={})=>put(x,z,o,()=>{const k=o.size||1;s.cone(0,0,0,.12*k,.09*k,.9*k,'iron',{});s.cone(0,.9*k,0,.2*k,.5*k,.35*k,'iron',{});s.flame(0,1.25*k,0,k);s.light(0,2*k,0,[1.35,.8,.4],o.r||11,{f:1})})
export const fire=(x,y,z,o={})=>{const k=o.size||1;s.flame(x,y,z,k);s.light(x,y+.8*k,z,[1.35,.8,.4],o.r||8*Math.sqrt(k),{f:1})}
export const light=(x,y,z,color,r)=>{s.light(x,y,z,glow({light:color},[1.25,.95,.62]),r||9)}
export const spray=(x,y,z)=>{s.items.push({t:'jet',p:W(x,y,z)})}
export const use=(kind,x,z,o={})=>{mark(String(kind),x,o.y||0,z,o.turn||0)}
export {here,hash,noise}
