// People and horses: one continuous body, not parts put together. Everything is a distance to a surface that flows from limb to limb;
// gpu/eye.hlsl walks each ray up to it. Here is only who has which limbs, and where they are in each moment of a step.
import {TAU} from './solid.mjs'
const N3=(x,y,z)=>{const l=Math.hypot(x,y,z)||1;return[x/l,y/l,z/l]}
// c colour, s shine, t weave (how rough the surface looks)
const M={skin:[.70,.50,.40,.12,.03],hair:[.20,.13,.08,.22,.35],grey:[.42,.40,.38,.18,.3],steel:[.52,.56,.61,1.5,.08],mail:[.30,.32,.35,.7,.75],gold:[.72,.52,.22,1.1,.1],leather:[.24,.15,.09,.3,.2],boot:[.13,.09,.07,.35,.15],blue:[.15,.19,.26,.06,.16],red:[.30,.10,.09,.08,.22],wine:[.30,.14,.16,.06,.16],linen:[.72,.69,.61,.04,.14],habit:[.25,.18,.12,.03,.22],black:[.07,.07,.085,.05,.16],white:[.80,.79,.75,.04,.1],drab:[.40,.34,.24,.03,.24],olive:[.23,.25,.16,.03,.22],straw:[.55,.44,.25,.05,.4],wood:[.34,.23,.14,.1,.25],coat:[.58,.565,.54,.22,.10],muzzle:[.40,.36,.35,.15,.1],mane:[.60,.58,.55,.2,.5],hoof:[.16,.14,.13,.3,.1],bay:[.30,.17,.10,.35,.12],eye:[.02,.02,.02,2,.0],glow:[1.6,1.05,.5,0,0]}
const IDS=Object.keys(M),MAT=IDS.map(k=>M[k]),ID=Object.fromEntries(IDS.map((k,i)=>[k,i]))
const colour=(v,d)=>{if(!v||v===true)return d;if(typeof v==='string')return ID[v]===undefined?d:v;const k='#'+v.map(q=>(+q).toFixed(3));if(ID[k]===undefined){ID[k]=MAT.length;IDS.push(k);MAT.push([...v,.05,.17])}return k}
// the six that are known by a letter, and anybody else by what is said of the clothes
const OLD={'@':{top:'blue',arm:'mail',leg:'mail',skirt:'coat',helm:1,plate:1,cloak:'red',sword:1},m:{top:'habit',skirt:'robe',hood:'habit',hold:'lantern',leg:'black',rope:1},n:{top:'black',skirt:'robe',leg:'black',wimple:1},p:{top:'drab',arm:'olive',leg:'olive',skirt:'coat',hat:'straw',cape:'olive',hold:'staff',bag:1},w:{top:'wine',skirt:'gown',leg:'black',hair:'hair',bun:1,apron:'linen',cape:'drab'},k:{top:'red',arm:'mail',leg:'mail',skirt:'coat',helm:1,plate:1,hold:'spear',shield:'red'}}
export const DRESS={...OLD};export const wear=(id,o)=>{const d={};for(const k of['top','arm','leg','hood','cloak','cape','apron','shield','hair','hatColor','belt','beard'])if(o[k])d[k]=colour(o[k],'drab');for(const k of['skirt','hat','hold','helm','plate','bun','bag','long','sword','tall','wide'])if(o[k]!==undefined)d[k]=o[k];d.top??='drab';d.leg??='black';d.arm??=d.top;d.skirt??='coat';if(o.hood===true)d.hood=d.top;if(!d.hair&&!d.hood&&!d.helm)d.hair='hair';DRESS[id]=d}
let L=[],G=0
// from a to b, ra to rb thick; w and d make it wider or flatter; k how softly it flows into the rest of its group
function P(a,b,ra,rb,m,o={}){let y=[b[0]-a[0],b[1]-a[1],b[2]-a[2]];const h=Math.hypot(...y);y=h>1e-6?y.map(v=>v/h):[0,1,0];const f=o.face||(Math.abs(y[2])>.8?[0,1,0]:[0,0,1]);let x=N3(y[1]*f[2]-y[2]*f[1],y[2]*f[0]-y[0]*f[2],y[0]*f[1]-y[1]*f[0]);const z=[x[1]*y[2]-x[2]*y[1],x[2]*y[0]-x[0]*y[2],x[0]*y[1]-x[1]*y[0]],sx=o.w||1,sz=o.d||1,s=Math.min(sx,sz,1),B=h?(ra-rb)/h:0,r=Math.max(ra,rb)*Math.max(sx,sz,1)+(o.fold||0)*1.3
  L.push({a,x,y,z,h,ra,rb,B,A:Math.sqrt(Math.max(1e-6,1-B*B)),sx,sz,s,k:o.k||.03,m:ID[m],g:o.g??G,n:o.n||0,fold:o.fold||0,ph:o.ph||0,c:[(a[0]+b[0])/2,(a[1]+b[1])/2,(a[2]+b[2])/2],R:h/2+r,open:o.open||0})}
const E=(c,rx,ry,rz,m,o={})=>{const r=ry;P([c[0],c[1]-1e-4,c[2]],[c[0],c[1]+1e-4,c[2]],r,r,m,{...o,w:rx/ry,d:rz/ry})}
// flat sides: from a to b, half as wide as hx and hz; a drum or a wheel round the line from a to b, r its hollow, thick around it; a hull along z
const flat=(a,b,hx,hz,m,o={})=>{P(a,b,hx,hz,m,o);const l=L.at(-1);l.form=1;l.R=l.h/2+Math.hypot(hx,hz);return l},drum=(a,b,r,thick,m,o={})=>{P(a,b,r,thick,m,o);const l=L.at(-1);l.form=2;l.R=l.h/2+r+thick;return l}
const box=([x,y,z],[w,h,d],m,o={})=>flat([x,y-h/2,z],[x,y+h/2,z],w/2,d/2,m,{face:[0,0,1],...o})
const hull=(z,w,h,long,m,deck,y=0)=>{P([0,y,z],[0,y+h,z],w/2,long/2,m,{face:[0,0,1]});const l=L.at(-1);l.form=3;l.deck=deck;l.R=Math.hypot(w/2,h,long/2)}
const wheel=(x,y,z,r,wide,m,turn,spokes=6)=>{G++;const t=Math.max(.03,r*.13);drum([x-wide/2,y,z],[x+wide/2,y,z],r-t,t,m);if(spokes)for(let i=0;i<spokes/2;i++){const a=turn+i*TAU/spokes,s=Math.sin(a)*(r-t),c=Math.cos(a)*(r-t);P([x,y-c,z-s],[x,y+c,z+s],t*.45,t*.45,m)}else drum([x-wide*.4,y,z],[x+wide*.4,y,z],0,r-t,'grey');P([x-wide*.7,y,z],[x+wide*.7,y,z],r*.15,r*.15,m)}
// ---- the skeleton
const add=(a,b,s=1)=>[a[0]+b[0]*s,a[1]+b[1]*s,a[2]+b[2]*s]
function joint(a,b,l1,l2,to){const d=[b[0]-a[0],b[1]-a[1],b[2]-a[2]],D=Math.min(Math.hypot(...d),(l1+l2)*.999),n=N3(...d),t=(l1*l1-l2*l2+D*D)/(2*D),h=Math.sqrt(Math.max(0,l1*l1-t*t)),q=to[0]*n[0]+to[1]*n[1]+to[2]*n[2],o=N3(to[0]-n[0]*q,to[1]-n[1]*q,to[2]-n[2]*q);return[a[0]+n[0]*t+o[0]*h,a[1]+n[1]*t+o[1]*h,a[2]+n[2]*t+o[2]*h]}
const foot=(p,S,lift,st=.6)=>{p-=Math.floor(p);if(p<st)return[S*(.5-p/st),0];const u=(p-st)/(1-st),e=u*u*(3-2*u);return[S*(e-.5),Math.sin(u*Math.PI)*lift]}
function head(c,yaw){const s=Math.sin(yaw),q=Math.cos(yaw),at=(x,y,z)=>[c[0]+x*q+z*s,c[1]+y,c[2]-x*s+z*q];G++
  P(at(0,-.16,-.02),at(0,-.05,0),.058,.055,'skin',{k:.03});E(at(0,.03,-.005),.078,.105,.098,'skin',{k:.04});P(at(0,-.075,.055),at(0,-.02,.04),.034,.05,'skin',{k:.04});P(at(0,.015,.085),at(0,-.018,.108),.011,.016,'skin',{k:.02});for(const e of[-1,1]){E(at(e*.077,.005,-.005),.012,.03,.02,'skin',{k:.01});E(at(e*.03,.018,.087),.013,.008,.008,'eye',{g:99,k:.001})}P(at(-.045,.043,.082),at(.045,.043,.082),.012,.012,'skin',{k:.02});return at}
// pose: '' standing or walking, else sit, lie, work, talk; t: seconds, for what the hands do
function person(D,ph,go,ride,pose='',t=0){L=[];G=0;if(pose==='sit'||pose==='lie')D={...D,...BARE,hat:pose==='lie'?0:D.hat,...(pose==='lie'?{cloak:0,cape:0,apron:0,bag:0,hair:D.hair||(D.hat||D.hood?'hair':0),hood:0,skirt:'robe'}:{})};const sit=pose==='sit',busy=pose==='work',tells=pose==='talk';if(busy)D={...D,hold:D.hold==='lantern'?D.hold:0}
  const long=D.skirt==='robe'||D.skirt==='gown',gown=D.skirt==='gown',S=go?1.25:0,bob=go?-.022*Math.cos(ph*2*TAU):0,sway=go?Math.sin(ph*TAU)*.018:0,by=ride?ride.seat:sit?-.4:bob,z0=ride?ride.z:0,lean=ride?.04:busy?.075:go*.035
  const hip=[sway,.95+by,z0],chest=[sway*.4,1.33+by,z0+lean],nk=[0,1.5+by,z0+lean+.005],W=D.top,arm=D.arm||D.top,lamp=D.hold==='lantern',staff=D.hold==='staff'||D.hold==='broom'||D.hold==='rod',spear=D.hold==='spear',load=D.hold==='basket'||D.hold==='crate'||D.hold==='thing'
  // legs
  G++;for(const s of[-1,1]){const h=add(hip,[s*.095,-.03,0]);let a,to=[s*.12,0,1];if(ride){a=[s*.36,ride.seat+.24,z0+.12];to=[s*.75,.1,1]}else if(sit){a=[s*.13,.09,.4+s*.04];to=[s*.1,1,1]}else{const f=foot(ph+(s>0?.5:0),S,.11);a=[s*.1+sway*.3,.09+f[1],f[0]+(go?0:s*.03)]}const kn=joint(h,a,.44,.43,to),m=D.leg,bt='boot';P(h,kn,.085,.058,m,{k:.04});P(kn,add(kn,[(a[0]-kn[0])*.4,(a[1]-kn[1])*.4,(a[2]-kn[2])*.4-.012]),.056,.058,m,{k:.03});P(add(kn,[(a[0]-kn[0])*.38,(a[1]-kn[1])*.38,(a[2]-kn[2])*.38-.01]),a,.06,.042,bt,{k:.02})
    const tip=ride||sit||go===0?0:Math.max(-.05,a[1]-.12)*.9;P(add(a,[0,-.035,-.03]),add(a,[s*.02,-.05-tip,.16]),.043,.036,bt,{k:.03,w:1.05});if(D.plate)E(add(kn,[0,0,.02]),.06,.07,.055,'steel',{g:20+s})}
  // trunk and what is worn over it
  G++;P(hip,chest,.145,.165,W,{d:.68,k:.06});P(add(chest,[-.13,.08,-.01]),add(chest,[.13,.08,-.01]),.085,.085,W,{k:.07});P(chest,nk,.12,.062,W,{k:.05,d:.85})
  if(sit){const w=long?.2:.165;P(add(hip,[0,.02,0]),[0,.51,.36],w*.92,w*.86,W,{fold:long?.024:.014,n:8,k:.06,d:.8});if(long)P([0,.47,.4],[0,.09,.42],.17,.235,W,{fold:.03,n:9,k:.07,d:.75})}
  else if(long){const fz=go?Math.sin(ph*TAU)*.06:0;P([sway,.07,z0+fz*.4-.015],add(hip,[0,.02,0]),gown?.31:.265,.135,W,{fold:.034,n:gown?11:8,ph:ph*2,k:.05,d:.86})}
  else if(ride)P(add(hip,[0,-.24,.02]),add(hip,[0,.02,0]),.27,.15,W,{fold:.022,n:9,k:.05,d:.9});else if(D.skirt!=='none')P([sway,.56+by,z0+(go?.012:0)],add(hip,[0,.03,0]),.205,.14,W,{fold:.026,n:8,ph:Math.sin(ph*TAU)*.8,k:.05,d:.82})
  G++;P(add(hip,[0,.075,.0]),add(hip,[0,.085,.0]),.158,.158,D.belt||(D.rope?'linen':D.wimple?'black':'leather'),{d:.72,k:.01});if(D.rope)P(add(hip,[.07,.05,.115]),add(hip,[.085,-.36,.16]),.013,.016,'linen')
  // arms
  const hands=[];G++;for(const s of[-1,1]){const sh=add(chest,[s*.185,.075,-.01]);let hd,to=[s*.35,-.2,-1];const sw=go?Math.sin((ph+(s>0?.0:.5))*TAU)*.27:0;if(ride){hd=[s*.07,ride.seat+1.12,z0+.36];to=[s,-.35,-.5]}else if(sit){const m=s>0?Math.max(0,Math.sin(t*.9)-.55)*2.2:0;hd=[s*(.13-.07*m),.66+.38*m,.27-.06*m];to=[s,-.6,-.3]}else if(busy){hd=[s*.15,1.02+Math.sin(t*4.2+(s>0?0:2.2))*.055,.37+Math.sin(t*2.1+s)*.05];to=[s,-.5,-.35]}else if(tells&&s>0&&!D.hold){hd=[.25,1.1+Math.sin(t*2.6)*.07,.27+Math.sin(t*1.7)*.05];to=[s,-.6,-.4]}else hd=[s*(.25-Math.abs(sw)*.1),.80+by+Math.abs(sw)*.12,z0+.06+sw]
    if(!ride&&!sit&&!busy){if(staff&&s>0)hd=[.34,1.08+by,z0+.26+sw*.25];if(spear&&s>0)hd=[.35,1.12+by,z0+.2];if(D.shield&&s<0){hd=[-.27,1.02+by,z0+.26];to=[-1,-.2,-.3]}if(lamp&&s>0)hd=[.27,1.02+by,z0+.34];if(load){hd=[s*.15,1.0+by,z0+.33];to=[s,-.5,-.35]}else if(D.wimple||long&&!go&&!D.hold){hd=[s*.045,1.02+by,z0+.235];to=[s,-.4,-.35]}}
    const el=joint(sh,hd,.30,.27,to);P(sh,el,.068,.052,arm,{k:.04});P(el,hd,long?.058:.05,D.skirt==='robe'?.078:.036,arm,{k:.03,...(D.skirt==='robe'?{fold:.01,n:5}:{})});hands.push(hd);G++;const v=N3(hd[0]-el[0],hd[1]-el[1],hd[2]-el[2]),hm=D.plate?'leather':'skin';P(hd,add(hd,v,.055),.033,.036,hm,{k:.02});P(add(hd,v,.05),add(hd,v,.11),.032,.02,hm,{k:.02});P(add(hd,[-s*.02,0,.015]),add(hd,[-s*.035,-.04,.05]),.013,.011,hm,{k:.015});G--;
    if(D.plate){const g=30+s;E(add(sh,[s*.02,.025,0]),.098,.07,.095,'steel',{g});P(add(sh,[s*.035,-.035,0]),add(sh,[s*.045,-.075,0]),.078,.07,'steel',{g:g+4,k:.01})}}G++
  const look=go?0:.18,hc=add(nk,[0,.18,.03]),H=head(hc,busy?0:look)
  if(D.helm&&D.cloak){G++;E(H(0,.06,-.012),.1,.115,.118,'steel',{k:.02});P(H(0,.05,.1),H(0,-.03,.125),.012,.01,'steel',{k:.012});for(const s of[-1,1])P(H(s*.082,.02,.035),H(s*.062,-.07,.06),.024,.018,'steel',{k:.02});P(H(0,.0,-.07),H(0,-.11,-.085),.09,.105,'mail',{k:.04});G++;P(H(0,.17,.05),H(0,.185,-.09),.013,.02,'gold',{k:.02});P(H(0,.19,-.04),H(0,.14,-.22),.03,.045,'red',{k:.04,fold:.012,n:5});P(H(0,.14,-.22),H(0,-.02,-.30),.045,.02,'red',{k:.05})
    }
  if(D.cloak){G++;const f=go*(.09+.02*Math.sin(ph*2*TAU));if(ride){P([0,ride.seat+.60,z0-.98],add(chest,[0,-.24,-.30]),.37,.29,D.cloak,{d:.30,fold:.055,n:8,ph:ph*4,k:.12});P(add(chest,[0,-.24,-.30]),add(chest,[0,.07,-.08]),.29,.16,D.cloak,{d:.4,fold:.04,n:8,ph:ph*4,k:.12});P(add(chest,[-.13,.1,-.05]),add(chest,[.13,.1,-.05]),.095,.095,D.cloak,{k:.05})}else{P([0,.20,z0-.27-f*2.2],add(chest,[0,.05,-.085]),.29,.15,D.cloak,{d:.4,fold:.05,n:8,ph:ph*4,k:.05});P(add(chest,[-.13,.1,-.05]),add(chest,[.13,.1,-.05]),.095,.095,D.cloak,{k:.05})}
    }
  if(D.sword){G++;const hx=add(hip,[-.19,.06,.05]);P(hx,add(hx,[-.06,-.62,-.42]),.024,.014,'leather',{w:1.4});P(hx,add(hx,[.012,.13,.09]),.014,.016,'leather',{g:50});P(add(hx,[.0,-.0,.09]),add(hx,[0,.05,-.08]),.012,.012,'steel',{g:51,face:[1,0,0]});E(add(hx,[.014,.15,.105]),.022,.022,.022,'gold',{g:52})}
  if(D.helm&&!D.cloak){G++;E(H(0,.055,-.01),.1,.115,.115,'steel',{k:.02});P(H(-.1,.03,0),H(.1,.03,0),.045,.045,'steel',{d:2.9,k:.02,w:1});P(H(0,.0,-.05),H(0,-.13,-.04),.09,.13,'mail',{k:.04})}
  if(spear){G++;const h=hands[1];P([h[0]+.02,.02,h[2]+.03],[h[0]+.02,2.25,h[2]+.03],.016,.014,'wood');P([h[0]+.02,2.22,h[2]+.03],[h[0]+.02,2.5,h[2]+.03],.034,.004,'steel',{d:.35,g:60})}
  if(D.shield){G++;const q=hands[0];P([q[0]-.06,.72+by,q[2]+.06],[q[0]-.06,1.24+by,q[2]+.06],.10,.235,D.shield,{d:.13,k:.02,face:[-.55,0,.83]});E([q[0]-.075,1.2+by,q[2]+.095],.05,.05,.04,'gold',{g:61})}
  if(D.hood){G++;P(H(0,-.15,-.03),H(0,-.09,-.09),.12,.105,D.hood,{k:.05,fold:.012,n:7})}
  if(D.rope){G++;P(H(0,.045,-.03),H(0,.05,-.035),.093,.093,'hair',{k:.02,d:1.02})}
  if(lamp){G++;const h=hands[1];P(add(h,[.01,-.06,.08]),add(h,[.01,-.2,.08]),.05,.05,'glow',{k:.01});P(add(h,[.01,-.045,.08]),add(h,[.01,.03,.08]),.06,.01,'leather',{g:70});P(add(h,[.01,-.25,.08]),add(h,[.01,-.24,.08]),.06,.06,'leather',{g:71,k:.01})}
  if(D.wimple){G++;E(H(0,.035,-.035),.105,.13,.115,'black',{k:.03});P(H(0,-.02,-.08),add(chest,[0,-.12,-.13]),.105,.2,'black',{d:.55,k:.05,fold:.02,n:7});G++;P(H(0,-.105,-.015),H(0,-.19,.0),.066,.115,'white',{k:.02,d:.95});P(H(-.05,.085,.06),H(.05,.085,.06),.03,.03,'white',{k:.02,g:72})}
  if(D.hat==='straw'||D.hat==='brim'){G++;const c=D.hatColor||(D.hat==='straw'?'straw':'leather');P(H(0,.075,-.01),H(0,.15,-.015),.105,.07,c,{k:.02});E(H(0,.078,0),.215,.016,.205,c,{k:.02})}
  if(D.hat==='cone'){G++;P(H(0,.065,0),H(0,.2,0),.23,.012,D.hatColor||'straw',{k:.02})}
  if(D.hat==='cap'){G++;E(H(0,.085,-.015),.1,.075,.108,D.hatColor||'leather',{k:.02})}
  if(D.hat==='scarf'){G++;E(H(0,.045,-.03),.095,.112,.108,D.hatColor||'linen',{k:.03});P(H(0,-.03,-.09),H(0,-.12,-.12),.06,.03,D.hatColor||'linen',{k:.04})}
  if(D.cape){G++;P(add(chest,[0,-.20,-.05]),add(chest,[0,.13,-.02]),.255,.105,D.cape,{d:.78,fold:.024,n:8,k:.04})}
  if(staff){G++;const h=hands[1];P([h[0]+.03,.02,h[2]+.06],[h[0]-.01,1.72,h[2]+.02],.016,.021,'wood');if(D.hold==='broom')P([h[0]+.03,.02,h[2]+.06],[h[0]+.024,.34,h[2]+.052],.09,.03,'straw',{g:75,fold:.012,n:9})}
  if(load){G++;const c=[0,.98+by,z0+.42];if(D.item)D.item(c,z0);else if(D.hold==='basket')P(add(c,[0,-.06,0]),add(c,[0,.08,0]),.13,.19,'straw',{fold:.008,n:16});else P(add(c,[-.14,.03,0]),add(c,[.14,.03,0]),.13,.13,'wood',{face:[0,0,1]})}
  if(D.beard)P(H(0,-.055,.06),H(0,-.17,.075),.058,.02,D.beard,{k:.03,g:74});if(D.bag){G++;P(add(hip,[-.2,-.05,.02]),add(hip,[-.2,.04,.02]),.09,.075,'leather',{w:.55})}
  if(D.hair&&D.hat!=='scarf'){G++;E(H(0,.045,-.03),.092,.11,.105,D.hair,{k:.03});if(D.bun)E(H(0,.03,-.135),.05,.052,.045,D.hair,{k:.03});if(D.long)P(H(0,.02,-.08),add(chest,[0,-.02,-.12]),.07,.05,D.hair,{k:.05,d:.7,fold:.01,n:5});if(D.bun||D.long){P(H(.075,.03,.02),H(.07,-.05,.01),.022,.014,D.hair,{k:.02});P(H(-.075,.03,.02),H(-.07,-.05,.01),.022,.014,D.hair,{k:.02})}}
  if(D.apron){G++;if(sit)P(add(hip,[0,.05,.1]),[0,.56,.4],.12,.16,D.apron,{d:.5,fold:.01,n:9,k:.03});else P([sway,.32,z0+.125],add(hip,[0,.02,.075]),.17,.095,D.apron,{d:.4,fold:.014,n:9,k:.03})}
  if(pose==='lie')down()
  const q=D.tall||1,wd=D.wide||1;if(q!==1||wd!==1)for(const p of L){const k=Math.sqrt(q*wd)*1;p.a=[p.a[0]*q*(wd>1?1+(wd-1)*.6:wd),p.a[1]*q,p.a[2]*q];p.c=[p.c[0]*q*(wd>1?1+(wd-1)*.6:wd),p.c[1]*q,p.c[2]*q];p.h*=q;p.ra*=k;p.rb*=k;p.R*=Math.max(q,k)*1.12;p.fold*=q;p.B=p.h>1e-3?(p.ra-p.rb)/p.h:0;p.A=Math.sqrt(Math.max(1e-6,1-p.B*p.B))}
  return L}
// what one does not have on oneself sitting or in bed
const BARE={hold:0,item:null,shield:0,sword:0,cloak:0,helm:0,plate:0}
// from standing to lying on the back, the head toward -z, a blanket over what is below the chest
function down(){const f=v=>[v[0],v[2],-v[1]];for(const p of L){for(const k of['x','y','z'])p[k]=f(p[k]);for(const k of['a','c']){const q=f(p[k]);p[k]=[q[0],q[1]*.8+.13,q[2]+.86]}}G=90;P([0,.13,.8],[0,.17,-.34],.31,.29,'linen',{d:.48,k:.02,fold:.018,n:7,face:[0,1,0]})}
function horse(ph,go,trot){L=[];G=0;const bob=go?Math.sin(ph*2*TAU)*(trot?.035:.012):0,y=1.18+bob,nod=go?Math.sin(ph*2*TAU+.6)*.03:0
  G++;P([0,y+.02,-.42],[0,y+.0,.34],.265,.262,'coat',{w:.86,k:.12});E([0,y+.08,-.58],.25,.27,.31,'coat',{k:.14});E([0,y+.0,.5],.215,.3,.25,'coat',{k:.14});E([0,y-.07,-.05],.235,.235,.42,'coat',{k:.1});P([0,y+.27,.32],[0,y+.22,-.2],.09,.1,'coat',{k:.12})
  const pn=[0,y+.12,.58],p1=[0,y+.46+nod,.92],poll=[0,y+.72+nod,1.08];P(pn,p1,.225,.135,'coat',{w:.62,k:.12});P(p1,poll,.135,.095,'coat',{w:.66,k:.08});const nose=[0,poll[1]-.42,poll[2]+.36]
  P(add(poll,[0,-.035,.05]),add(poll,[0,-.2,.2]),.112,.082,'coat',{w:.72,k:.05});P(add(poll,[0,-.2,.2]),nose,.078,.055,'coat',{w:.78,k:.05});E(add(poll,[0,-.13,.05]),.066,.105,.09,'coat',{k:.04});E(nose,.052,.058,.062,'muzzle',{k:.05})
  for(const s of[-1,1]){P(add(poll,[s*.045,.03,-.01]),add(poll,[s*.06,.155,.015]),.03,.008,'coat',{k:.02,d:.6});E(add(poll,[s*.074,-.095,.115]),.012,.02,.02,'eye',{g:98});E(add(nose,[s*.036,.012,.035]),.012,.014,.014,'eye',{g:97})}
  // legs: hind and fore, each in its turn
  const four=trot?[0,.5,.5,0]:[0,.5,.75,.25],SL=trot?1.5:1.25;[[-1,-.62],[1,-.62],[-1,.45],[1,.45]].forEach(([s,z],i)=>{const hind=i<2,f=go?foot(ph+four[i],SL,trot?.2:.13,trot?.5:.64):[hind&&s>0?.12:0,hind&&s>0?.03:0],fx=s*.135,ft=[fx,.10+f[1],z+f[0]*.8+(hind?-.06:.04)];G++
    if(hind){const hp=[s*.13,y+.02,z+.03],pas=[fx,ft[1]+.16,ft[2]-.05],hk0=joint(hp,pas,.60,.46,[0,0,-1]),st=joint(hp,hk0,.34,.34,[0,0,1]);P(hp,st,.19,.115,'coat',{w:.72,k:.1,g:1});P(st,hk0,.112,.056,'coat',{w:.8,k:.05,g:1});P(hk0,pas,.052,.038,'coat',{k:.03,g:1});P(pas,ft,.037,.045,'coat',{k:.02,g:1});P(add(ft,[0,-.02,.015]),add(ft,[0,-.06,.03]),.052,.066,'hoof',{k:.01})}
    else{const sh=[s*.13,y-.06,z+.07],pas=[fx,ft[1]+.15,ft[2]-.04],kn=joint(sh,pas,.47,.42,[0,0,1]);P(sh,kn,.13,.062,'coat',{w:.72,k:.09,g:1});P(kn,pas,.056,.037,'coat',{k:.03,g:1});P(pas,ft,.036,.044,'coat',{k:.02,g:1});P(add(ft,[0,-.02,.015]),add(ft,[0,-.06,.03]),.05,.064,'hoof',{k:.01})}})
  L.sort((a,b)=>a.g-b.g);const mx=Math.max(...L.filter(p=>p.g<90).map(p=>p.g));G=mx+1
  P(add(poll,[0,.05,.03]),add(p1,[-.0,.12,-.10]),.04,.06,'mane',{w:.9,k:.06,fold:.02,n:4});P(add(p1,[0,.12,-.10]),[0,y+.36,.5],.062,.045,'mane',{w:.9,k:.06,fold:.02,n:4});P(add(p1,[.07,.1,-.05]),add(p1,[.115,-.12,-.05]),.05,.03,'mane',{w:.5,k:.06,fold:.015,n:4});P([.06,y+.38,.62],[.13,y+.16,.62],.055,.035,'mane',{w:.5,k:.06,fold:.015,n:4});P(add(poll,[0,.03,.06]),add(poll,[0,-.08,.13]),.03,.018,'mane',{k:.03})
  const tw=go?Math.sin(ph*TAU)*.06:.02;G++;P([0,y+.2,-.86],[tw*.5,y-.05,-1.02],.05,.075,'mane',{k:.07});P([tw*.5,y-.05,-1.02],[tw,y-.62,-.98],.078,.03,'mane',{k:.07,fold:.022,n:5})
  // saddle, cloth and bridle
  G++;P([0,y+.05,-.24],[0,y+.05,.14],.262,.262,'blue',{w:.93,k:.02});L[L.length-1].cloth=1;G++;P([0,y+.29,-.15],[0,y+.285,.08],.10,.085,'leather',{w:1.5,d:.55,k:.04});P([-.09,y+.37,-.2],[.09,y+.37,-.2],.04,.04,'leather',{k:.05});P([0,y+.33,.09],[0,y+.40,.12],.045,.03,'leather',{k:.05})
  G++;const a=add(poll,[0,-.26,.255]);P(add(a,[-.052,0,0]),add(a,[.052,0,0]),.055,.055,'leather',{d:.95,k:.01});L.at(-1).ra=L.at(-1).rb=.05;for(const s of[-1,1]){P(add(a,[s*.062,0,0]),add(poll,[s*.078,.0,.0]),.009,.009,'leather',{g:80});P(add(a,[s*.06,-.05,.03]),[s*.1,y+.62,.25],.007,.007,'leather',{g:81+s})}return{seat:y+.36-.95,z:-.06}}
// the limbs of one figure at a moment of its step (0 to 1): 'R' the rider and the horse, 'H' the horse alone, else how somebody is dressed
export function limbs(id,ph,go,trot,pose,t){let r;if(id!=='R'&&id!=='H')r=person(DRESS[id]||DRESS.p,ph,go?1:0,null,pose,t);else{const seat=horse(ph,go?1:0,trot),h=L;r=h;if(id==='R'){const m=person(DRESS['@'],ph,go?1:0,seat);for(const p of m)p.g+=200;r=h.concat(m)}}return r.sort((a,b)=>a.g-b.g)}
// what they are made of, two rows each: colour and shine, then weave and whether it glows
export const skin=()=>Float32Array.from(MAT.flatMap((m,i)=>[...m.slice(0,4),m[4],i===ID.glow||m[5]?1:0,0,0]))
// a colour that gives light of its own, so strongly
export const neon=(v,k=1)=>{const n='*'+v.map(q=>(+q).toFixed(3))+'x'+(+k).toFixed(2);if(ID[n]===undefined){ID[n]=MAT.length;IDS.push(n);MAT.push([...v.map(q=>q*k),0,0,1])}return n}

// ---- for what is no person (things.mjs): the same limbs
export const begin=()=>{L=[];G=0},group=()=>++G,done=()=>L.sort((a,b)=>a.g-b.g),tint=v=>colour(v,'drab')
export {P,E,flat,drum,box,hull,wheel,joint,foot,add,tint as colour}
// a figure's limbs put somewhere on another's: turned by yaw, then moved
export function put(l,[x,y,z],yaw,g){const s=Math.sin(yaw),c=Math.cos(yaw),r=v=>[v[0]*c+v[2]*s,v[1],-v[0]*s+v[2]*c],m=v=>{const q=r(v);return[q[0]+x,q[1]+y,q[2]+z]};for(const p of l){p.a=m(p.a);p.c=m(p.c);p.x=r(p.x);p.y=r(p.y);p.z=r(p.z);p.g+=g}return l}
// somebody dressed so, astride of what carries them
export const astride=(id,seat)=>person(DRESS[id]||DRESS.p,0,0,seat)

// the colour behind a name (sprite.mjs paints with the same ones), and whether it shines like metal or gives light
export const dye=id=>{const i=ID[id]??ID.drab,m=MAT[i];return{c:m.slice(0,3),metal:m[3]>.6,glow:i===ID.glow||!!m[5]}}
