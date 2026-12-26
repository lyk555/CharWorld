// Where the pieces of a world that grows lie, and how two of them meet: what comes to a border on the one side (roads, water, how high the ground is), what whoever builds the
// other side is told of it, and how the land there is brought to the same height. Imports nothing of the engine: the picture, the builder's closed room and main all use it.
//   plan.json of a region, all in the region's own metres; along the sides e and w from north to south, along n and s from west to east:
//   {v, id, cell: [i, j], from: the side whoever wished for it comes from, at: [x, z], size: [w, d], map: [columns, rows], wish, world: {title, about}, sides: {e, w, n, s}, grounds: {letter: {like, color}}, matters, near: [{name, side, far, x, z, high}], names, folk: [who is drawn in those beside it]}
//   a side: null while nothing is there, or {with: whose it is, title, about, letters: the ground of each cell along it, runs: [{kind, letter, like, from, to, deep, y}], heights: 0 or one for every half metre}
import fs from 'fs';import path from 'path';import {fileURLToPath} from 'url'
export const SIDES=['e','w','n','s'],NAMES={e:'东',w:'西',n:'北',s:'南'},BACK={e:'w',w:'e',n:'s',s:'n'}
const DIR={e:[1,0],w:[-1,0],n:[0,-1],s:[0,1]},clamp=(v,a,b)=>v<a?a:v>b?b:v,smooth=t=>{t=clamp(t,0,1);return t*t*(3-2*t)},upright=s=>s==='e'||s==='w',same=(a,b)=>JSON.stringify(a)===JSON.stringify(b)
// what was built of a folder's own world.js: built.json, or home.json beside it while built.json holds the regions too
export const builtOf=d=>{const f=path.join(d,'home.json');return fs.existsSync(f)?f:path.join(d,'built.json')}
// the regions that are listed. When the list is there but cannot be read (broken off, spoilt by hand), which they are stands in what was last put together of them, else in their plans: a world never stays shut for it
export const regionsOf=d=>{const f=path.join(d,'regions.json'),sound=L=>L.filter(r=>r?.id&&r.at?.length===2&&r.at.every(Number.isFinite)),json=f=>JSON.parse(fs.readFileSync(f,'utf8').replace(/^\ufeff/,''));if(!fs.existsSync(f))return[];try{return sound(json(f))}catch{}
  try{return sound(read(path.join(d,'built.json')).head.regions.map(({id,at,size})=>({id,at,size})))}catch{}
  try{return fs.readdirSync(path.join(d,'regions')).filter(id=>fs.existsSync(path.join(d,'regions',id,'built.json'))).flatMap(id=>{try{const{at,size}=json(path.join(d,'regions',id,'plan.json'));return sound([{id,at,size}])}catch{return[]}})}catch{return[]}}
const partOf=(d,id)=>id?path.join(d,'regions',id):d
// the head of what was built and, when they are asked for, its halls: engine/file.mjs says how the file is laid out
function read(f,all){const b=fs.readFileSync(f);let e=b.indexOf(10);const head=JSON.parse(b.toString('utf8',0,e<0?b.length:e)),halls=[];if(all)for(let i=0;i<head.index&&e>=0;i++){const n=b.indexOf(10,e+1),q=JSON.parse(b.toString('utf8',e+1,n<0?b.length:n));if(!q.halls)break;for(const h of q.halls)halls.push(h);e=n}return{head,halls}}

// ---- where the pieces lie. Each is as large as the first one (a very small or very large one: 96 to 480 metres), edge to edge; those beside the first, straight on, are as wide as it is.
// It goes by how large the first one was when they were begun: should it be made larger afterwards, the others stay where they are
const step=v=>clamp(v,96,480),CELL=/^(?:([ew])(\d+))?(?:([ns])(\d+))?$/,cellOf=id=>{const m=id&&CELL.exec(id);return m?[(m[1]==='w'?-1:1)*(m[2]||0),(m[3]==='n'?-1:1)*(m[4]||0)]:null}
export const idOf=([i,j])=>(i?(i>0?'e':'w')+Math.abs(i):'')+(j?(j<0?'n':'s')+Math.abs(j):'')
export function gridOf(R){const G=[0,1].map(k=>{for(const q of R){const c=cellOf(q.id)?.[k];if(c)return{w:2*(Math.abs(q.at[k])-(Math.abs(c)-.5)*q.size[k]),W:q.size[k]}}return{w:R[0].size[k],W:step(R[0].size[k])}})
  return{at:c=>c.map((i,k)=>i?Math.sign(i)*(G[k].w/2+(Math.abs(i)-.5)*G[k].W):0),size:c=>c.map((i,k)=>i?G[k].W:G[k].w),cell:p=>p.map((v,k)=>{const e=Math.abs(v)-G[k].w/2;return e<=0?0:Math.sign(v)*Math.ceil(e/G[k].W)}),first:G.map(g=>g.w)}}
const over=(q,at,size)=>[0,1].every(k=>Math.abs(q.at[k]-at[k])<(q.size[k]+size[k])/2-.01)
// the sides of the piece one is in (or nearest to) where nothing has been built yet, the nearest first. d: how far it is to that border, less than nothing past it
export function rimOf(head,x,z){const R=head.regions||[{id:'',at:[0,0],size:head.size}],G=gridOf(R),P=[x,z];let q=R[0],e=1e18;for(const r of R){const v=Math.max(0,Math.abs(x-r.at[0])-r.size[0]/2,Math.abs(z-r.at[1])-r.size[1]/2);if(v<e){e=v;q=r}}
  const out=[];for(const s of SIDES){const D=DIR[s],k=upright(s)?0:1,p=P.map((v,i)=>i===k?q.at[i]+D[i]*(q.size[i]/2+1):clamp(v,q.at[i]-q.size[i]/2+.5,q.at[i]+q.size[i]/2-.5)),cell=G.cell(p),at=G.at(cell),size=G.size(cell);if(!R.some(r=>over(r,at,size)))out.push({side:s,cell,id:idOf(cell),d:q.size[k]/2-(P[k]-q.at[k])*D[k]})}
  return out.sort((a,b)=>a.d-b.d)}

// ---- what comes to a side
const PLAIN={',':'grass',':':'paving','.':'earth','~':'water'},free=ok=>[...'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ'].find(ok),likeOf=(g,c)=>g[c]?.like||PLAIN[c]||null,WALK=new Set(['paving','earth','boards','sand','snow'])
// the ground of any cell of a map; a mark on it takes the ground beside it (as engine/world.mjs does)
const mapOf=h=>{const R=h.rows.map(r=>[...r]);return{n:R.length,m:R[0].length,at(r,c){const ch=R[r][c];if(likeOf(h.grounds,ch))return ch;for(let d=1;d<9;d++)for(const[a,b]of[[d,0],[-d,0],[0,1],[0,-1]]){const q=R[r+b*Math.ceil(d/3)]?.[c+a];if(q&&likeOf(h.grounds,q))return q}return','}}}
// the k-th cell along a side, i cells in from it
const along=(M,s,k,i=0)=>s==='e'?M.at(k,M.m-1-i):s==='w'?M.at(k,i):s==='n'?M.at(i,k):M.at(M.n-1-i,k)
export const sideOf=(h,s,M=mapOf(h))=>Array.from({length:upright(s)?M.n:M.m},(_,k)=>along(M,s,k))
// every stretch of one ground along a side, and how many metres it goes on inward. What has to go on across the border is a road, or water that is more than a pond at the edge
export function runsOf(h,s){const M=mapOf(h),L=sideOf(h,s,M),w=upright(s)?4:2,o=L.length*w/2,far=upright(s)?M.m:M.n,count={},runs=[];for(const c of L)count[c]=(count[c]||0)+1;const most=Object.keys(count).sort((a,b)=>count[b]-count[a])[0]
  for(let a=0,i=1;i<=L.length;i++)if(L[i]!==L[a]){let deep=0;for(let k=a;k<i;k++){let n=0;while(n<far&&along(M,s,k,n)===L[a])n++;deep=Math.max(deep,n)}
    const like=likeOf(h.grounds,L[a])||'grass',from=a*w-o,to=i*w-o;deep*=upright(s)?2:4;runs.push({kind:like==='water'?deep>=16||to-from>24?'water':'patch':L[a]!==most&&WALK.has(like)&&to-from<=12&&deep>=16?'road':'ground',letter:L[a],like,from,to,deep});a=i}
  return{most,runs}}
// how high the ground is along a side, for every half metre; 0: level all along
function heightsOf(h,s){const L=h.land;if(!L)return 0;const raw=Uint8Array.from(Buffer.from(L.h,'base64')).buffer,G=L.tall?new Float32Array(raw):new Int16Array(raw),q=L.q||2,{w,d}=L,n=upright(s)?d:w,at=k=>G[s==='e'?k*w+w-1:s==='w'?k*w:s==='n'?k:(d-1)*w+k]/200
  const v=Array.from({length:(n-1)/q*2+1},(_,i)=>{const a=i/2*q,k=Math.min(n-2,Math.floor(a)),t=a-k;return +(t?at(k)+(at(k+1)-at(k))*t:at(k)).toFixed(4)});return v.every(v=>Math.abs(v)<.005)?0:v}
// what lies past each side of a piece (at, size) that is to be built beside P: [{id, at, head}, …]
function around(at,size,P){const sides={},grounds={},taken={};for(const s of SIDES){const D=DIR[s],k=upright(s)?0:1,u=1-k,line=at[k]+D[k]*size[k]/2;sides[s]=null
    let n=null,most=.01;for(const q of P){const z=q.head.size,e=Math.min(at[u]+size[u]/2,q.at[u]+z[u]/2)-Math.max(at[u]-size[u]/2,q.at[u]-z[u]/2);if(Math.abs(q.at[k]-D[k]*z[k]/2-line)<.5&&e>most){most=e;n=q}}if(!n)continue
    // the neighbour may be longer or shorter than this side and lie a little further on: what is known at its end goes on past it
    const h=n.head,b=BACK[s],w=upright(s)?4:2,half=size[u]/2,off=at[u]-n.at[u],L=sideOf(h,b),H=heightsOf(h,b),up=v=>H?H[clamp(Math.round((v+off+h.size[u]/2)*2),0,H.length-1)]:0,to={}
    // two neighbours may write one letter for different grounds: here each ground has one of its own
    for(const c of new Set(L)){const g=h.grounds[c]||{like:PLAIN[c]||'grass'},l=same(taken[c]||g,g)?c:Object.keys(taken).find(k=>same(taken[k],g))||free(k=>!taken[k]&&!P.some(q=>q.head.grounds[k]))||c;taken[l]=g;if(h.grounds[c]||l!==c)grounds[l]=g;to[c]=l}
    const heights=H?Array.from({length:half*4+1},(_,i)=>up(i/2-half)):0;sides[s]={with:n.id,title:h.title,about:h.about||'',letters:Array.from({length:size[u]/w},(_,i)=>to[L[clamp(Math.floor((i*w+w/2-half+off+h.size[u]/2)/w),0,L.length-1)]]).join(''),
      runs:runsOf(h,b).runs.map(r=>({...r,letter:to[r.letter],from:Math.max(-half,r.from-off),to:Math.min(half,r.to-off)})).filter(r=>r.to>r.from).map(r=>({...r,y:+up((r.from+r.to)/2).toFixed(2)})),heights:heights&&heights.every(v=>Math.abs(v)<.005)?0:heights}}
  return{sides,grounds}}

// ---- the plan of a piece that is not there yet, beside those that are
// what every world has without having said so (engine/build.mjs)
const OWN=new Set('planks plaster timbered brick thatch shingle timber rock sandy turf paper cloth dirt'.split(' '))
// the names of the materials in what stands within reach of a stretch of ground, those used most first
function usedAt(d,q,box){const n=new Map();q.head.blocks.forEach(b=>{const c=b.box;if(!c||c[0]>box[2]||c[3]<box[0]||c[2]>box[3]||c[5]<box[1])return;try{for(const m of fs.readFileSync(path.join(partOf(d,q.id),'blocks',b.h+'.json'),'utf8').matchAll(/"m2?":("(?:[^"\\]|\\.)*")/g)){const k=JSON.parse(m[1]);n.set(k,(n.get(k)||0)+1)}}catch{}});return n}
export function planOf(root,w,cell,wish='',from){const d=path.join(root,'worlds',w),P=[{id:'',at:[0,0]},...regionsOf(d)].flatMap(r=>{try{return[{id:r.id,at:r.at,...read(builtOf(partOf(d,r.id)),true)}]}catch(e){if(!r.id)throw e;return[]}}),G=gridOf(P.map(q=>({id:q.id,at:q.at,size:q.head.size}))),at=G.at(cell),size=G.size(cell),home=P[0].head,{sides,grounds}=around(at,size,P)
  const near=[],used=new Map(),MT={};for(const s of SIDES){const n=sides[s]&&P.find(q=>q.id===sides[s].with);if(!n)continue;const D=DIR[s],k=upright(s)?0:1,u=1-k,X=n.at[0]-at[0],Z=n.at[1]-at[1],line=D[k]*size[k]/2,far=(a,b)=>D[k]>0?a-line:line-b
    for(const h of n.halls)if(h.name&&h.box){const b=[h.box[0]+X,h.box[2]+Z,h.box[3]+X,h.box[5]+Z],e=Math.max(0,far(b[k],b[k+2]));if(e<=40&&b[u]<size[u]/2+40&&b[u+2]>-size[u]/2-40)near.push({name:h.name,side:s,far:Math.round(e),x:[Math.round(b[0]),Math.round(b[2])],z:[Math.round(b[1]),Math.round(b[3])],high:Math.round(h.box[4])})}
    const box=[0,0,0,0];box[k]=D[k]>0?line:line-60;box[k+2]=D[k]>0?line+60:line;box[u]=-size[u]/2;box[u+2]=size[u]/2;for(const[m,c]of usedAt(d,n,[box[0]-X,box[1]-Z,box[2]-X,box[3]-Z]))if(n.head.MT[m]&&!OWN.has(m)){if(!MT[m])MT[m]=n.head.MT[m];used.set(m,(used.get(m)||0)+c)}for(const m in n.head.MT)if(!OWN.has(m)&&!MT[m]){MT[m]=n.head.MT[m];used.set(m,0)}}
  return{v:1,id:idOf(cell),cell,from:sides[from]?from:undefined,at,size,map:[size[0]/2,size[1]/4],wish,world:{title:home.title,about:home.about||''},sides,grounds,matters:Object.fromEntries([...used].sort((a,b)=>b[1]-a[1]).slice(0,16).map(([m])=>[m,MT[m]])),near:near.sort((a,b)=>a.far-b.far),names:[...new Set(P.flatMap(q=>q.head.halls.map(h=>h.name)))],folk:[...new Set(P.filter(q=>SIDES.some(s=>sides[s]?.with===q.id)).flatMap(q=>q.head.people.map(p=>p.name)).filter(Boolean))]}}
// a neighbour has been changed since a piece was planned: its plan as it has to be now, or null when it still holds (heights within a centimetre). P: the pieces that were there before it, [{id, at, head}, …]
export function again(plan,P){if(SIDES.some(s=>plan.sides[s]&&!P.some(q=>q.id===plan.sides[s].with)))return null;const now=around(plan.at,plan.size,P),is=(p,s)=>{const q=p.sides[s];return q&&[q.with,[...q.letters].map(c=>p.grounds[c]||c),q.runs.map(r=>[r.kind,r.from,r.to])]},high=(q,i)=>q.heights?q.heights[i]:0
  const holds=s=>{const a=plan.sides[s],b=now.sides[s];if(!same(is(plan,s),is(now,s)))return false;if(a)for(let i=0,n=(a.heights||b.heights||[]).length;i<n;i++)if(Math.abs(high(a,i)-high(b,i))>.01)return false;return true};return SIDES.every(holds)?null:{...plan,...now}}

// ---- two lands meet: L (engine/melt.mjs shape) is brought to the heights P: {e: [one for each of its steps along the side], …}. What it is off by at the border is added, fading over `fade` metres or,
// where it is much, over three times as many metres as it is high, so that no wall comes of it; where two such sides meet what they have in common counts once
export function meet(L,P,fade=12){const{w,d,h,q}=L,D={},far={};for(const s in P){const n=upright(s)?d:w,a=new Float64Array(n);let m=0;for(let k=0;k<n;k++){a[k]=P[s][k]-h[s==='e'?k*w+w-1:s==='w'?k*w:s==='n'?k:(d-1)*w+k];m=Math.max(m,Math.abs(a[k]))}D[s]=a;far[s]=Math.max(fade,Math.min(3*m,(upright(s)?w:d)/q/2))}
  const f=(s,t)=>D[s]?1-smooth(t/q/far[s]):0;for(let j=0;j<d;j++){const N=f('n',j),S=f('s',d-1-j);for(let i=0;i<w;i++){const W=f('w',i),E=f('e',w-1-i);if(!(N||S||W||E))continue;let v=0;if(W)v+=W*D.w[j];if(E)v+=E*D.e[j];if(N)v+=N*D.n[i];if(S)v+=S*D.s[i]
      for(const[a,A,k]of[['w',W,0],['e',E,w-1]])if(A){if(N)v-=A*N*(D[a][0]+D.n[k])/2;if(S)v-=A*S*(D[a][d-1]+D.s[k])/2}h[j*w+i]+=v}}}

// ---- what does not fit where a piece that has been built meets the others. o: {head, halls, rooms}; ok(x, y, z): can one walk there from its '@'
const num=v=>String(+(+v).toFixed(5)).replace(/^(-?)0\./,'$1.'),js=v=>Array.isArray(v)?`[${v.map(js).join(',')}]`:v&&typeof v==='object'?`{${Object.entries(v).filter(e=>e[1]!==undefined).map(([k,v])=>`${/^[\w$]+$/.test(k)?k:JSON.stringify(k)}:${js(v)}`).join(',')}}`:typeof v==='number'?num(v):typeof v==='string'?`'${v.replace(/[\\']/g,'\\$&').replace(/\n/g,'\\n')}'`:String(v)
// from the border inward, `deep` metres, at `v` along it
const into=(s,size,v,deep)=>{const x=DIR[s][0]*size[0]/2,z=DIR[s][1]*size[1]/2;return upright(s)?[[x,v],[x-DIR[s][0]*deep,v]]:[[v,z],[v,z-DIR[s][1]*deep]]}
const roadOf=(c,s,size,r)=>`path(${js(c)},${js(into(s,size,(r.from+r.to)/2,20))},${num(r.to-r.from)})`,groundOf=(c,g)=>`ground(${js(c)},${js({like:g.like,color:g.color||undefined})})`
export function misfits(plan,{head,halls,rooms},ok){const out=[],near={};for(const s of SIDES){const q=plan.sides[s];if(!q)continue;const k=upright(s)?0:1,ax=k?'x':'z',L=sideOf(head,s),w=k?2:4,o=L.length*w/2,{most,runs}=runsOf(head,s),of=(g,c)=>g[c]||{like:PLAIN[c]||'grass'},there=c=>of(plan.grounds,c),here=c=>of(head.grounds,c),cut=r=>[Math.round((r.from+o)/w),Math.round((r.to+o)/w)]
    // what most of the neighbour's ground there is: a road that only runs out onto the same does not go on
    const n={};for(const r of q.runs)if(r.kind==='ground')n[r.letter]=(n[r.letter]||0)+r.to-r.from;const wide=Object.keys(n).sort((a,b)=>n[b]-n[a])[0]
    for(const r of q.runs){const[a,b]=cut(r),C=L.slice(a,b),at=`${ax} ${num(r.from)} to ${num(r.to)}`;if(!C.length)continue
      if(r.kind==='road'){const road=there(r.letter);if(C.filter(c=>same(here(c),road)||WALK.has(here(c).like)&&c!==most&&!(wide&&same(here(c),there(wide)))).length*2<C.length){const known=[...Object.keys(head.grounds),...Object.keys(PLAIN)].find(c=>same(here(c),road)),l=known||(head.grounds[r.letter]?free(c=>!head.grounds[c]&&!plan.grounds[c]):r.letter);out.push(`border ${s}: the road at ${at} does not go on: ${known?'':groundOf(l,road)+';'}${roadOf(l,s,head.size,r)}`)}
        else if(ok){const[,p]=into(s,head.size,(r.from+r.to)/2,3);if(!ok(p[0],r.y,p[1]))out.push(`border ${s}: the road at ${at} cannot be reached from '@'`)}}
      if(r.kind==='water'){const dry=C.map((c,i)=>here(c).like==='water'?-1:i).filter(i=>i>=0);if(dry.length*4>C.length)out.push(`border ${s}: at ${ax} ${num(r.from+dry[0]*w)} to ${num(r.from+dry.at(-1)*w+w)} there is water on the other side, here it is '${C[dry[0]]}'`)}}
    // and what comes to it from here, where the others have nothing that goes on: it would be cut off straight. (In a corner the strip along the next side lies there.)
    for(const r of runs){if(r.from===-o&&plan.sides[k?'w':'n']||r.to===o&&plan.sides[k?'e':'s'])continue;const[a,b]=cut(r),C=[...q.letters].slice(a,b),off=C.map((c,i)=>r.kind==='water'?there(c).like==='water'?-1:i:WALK.has(there(c).like)?-1:i).filter(i=>i>=0),at=(a,b)=>`${ax} ${num(r.from+a*w)} to ${num(r.from+b*w)}`
      if(r.kind==='road'&&off.length*2>C.length&&!C.some(c=>same(there(c),here(r.letter))))out.push(`border ${s}: your road at ${at(0,C.length)} breaks off there, no road goes on over the other side: let it end 8 m or more from the border, or join one that does`)
      if(r.kind==='water'&&off.length*4>C.length)out.push(`border ${s}: your water at ${at(off[0],off.at(-1)+1)} breaks off there, the other side is dry: keep it 8 m or more from the border, or let it leave by another side`)}
    for(const r of rooms){if(!r.g)continue;const e=Math.abs(k?r.S:r.C)*r.hw+Math.abs(k?r.C:r.S)*r.hd,v=head.size[k]/2-((k?r.z:r.x)*DIR[s][k]+e),i=s+r.g;if(v<8&&!(near[i]?.v<=v))near[i]={v,s,g:r.g}}}
  for(const{v,s,g}of Object.values(near))out.push(`border ${s}: ${halls[g-1].name||halls[g-1].c} stands ${v.toFixed(1)} m from it; nothing with rooms within 8 m`);return out}

// ---- what whoever builds the piece is told
const GROUND={grass:'草地',paving:'石板地',earth:'泥地',sand:'沙地',snow:'雪地',boards:'木板地',water:'水'},ROAD={paving:'石板路',earth:'泥路',boards:'木板路',sand:'沙路',snow:'雪路'},COUNT=['','一','两','三','四','五','六','七','八','九','十'],many=n=>COUNT[n]||String(n)
const stretch=r=>`${num(r.from)} 到 ${num(r.to)}`,list=(L,n,more)=>L.slice(0,n).join('、')+(L.length>n?more(L.length-n):'')
// the ground along a side, roads and ponds left out: they lie on what is beside them
const beds=q=>{const L=[];for(const r of q.runs)if(r.kind==='ground'||r.kind==='water'){const b=L.at(-1);if(b){b.to=r.from;if(b.letter===r.letter){b.to=r.to;continue}}L.push({letter:r.letter,like:r.like,from:b?r.from:q.runs[0].from,to:r.to})}if(L.length)L.at(-1).to=q.runs.at(-1).to;else if(q.runs.length)L.push({letter:q.runs[0].letter,like:q.runs[0].like,from:q.runs[0].from,to:q.runs.at(-1).to});return L}
// where whoever plays comes in, at the side they stand on when they wish for it if that can be walked: the widest road, that nearest the middle first; without a road the longest stretch of dry ground. Coming from the first place counts before the others
export function gateOf(plan){const S=SIDES.filter(s=>plan.sides[s]).sort((a,b)=>!!plan.sides[a].with-!!plan.sides[b].with),mid=r=>Math.abs(r.from+r.to)/2,L=S.flatMap((s,i)=>plan.sides[s].runs.map(r=>({s,i,r}))),wide=o=>o.r.to-o.r.from
  const in_=L=>L.filter(o=>o.r.kind==='road').sort((a,b)=>a.i-b.i||wide(b)-wide(a)||mid(a.r)-mid(b.r))[0]||L.filter(o=>o.r.like!=='water').sort((a,b)=>a.i-b.i||wide(b)-wide(a))[0],o=in_(L.filter(o=>o.s===plan.from))||in_(L);return o?{side:o.s,run:o.r,at:into(o.s,plan.size,(o.r.from+o.r.to)/2,4)[1]}:null}
export function briefOf(plan){const{size:[w,d],map,sides}=plan,S=SIDES.filter(s=>sides[s]),free=SIDES.filter(s=>!sides[s]),edge=s=>`${upright(s)?'x':'z'}=${num(DIR[s][0]*w/2+DIR[s][1]*d/2)}`,T=[],gate=gateOf(plan),call=s=>`「${sides[s].title||'第一块地方'}」`,main=gate?.side||S[0]
  T.push(`你要造的是一个大世界里的一块。${S.map((s,i)=>`${i?'':'它'}${NAMES[s]}边紧挨着已经造好的${call(s)}${sides[s].about?`：${sides[s].about.replace(/[。！？.!?]+$/,'')}`:''}。`).join('')}${main?`玩家会从${NAMES[main]}边走过来。`:''}你只写这一块，用 title 给它起自己的名字；坐标是它自己的：0,0 在这一块正中。`)
  T.push(`大小已经定了，必须正好是 map(${map[0]},${map[1]},…)：x ${num(-w/2)} 到 ${num(w/2)}，z ${num(-d/2)} 到 ${num(d/2)}。`)
  const grounds=[],fills=[],roads=[],ax=s=>upright(s)?'z':'x',upto=20;for(const c in plan.grounds)grounds.push(groundOf(c,plan.grounds[c]))
  for(const s of S){const q=sides[s],L=[],R=new Map();for(const r of q.runs)if(r.kind==='road'){const k=r.letter;R.set(k,[...(R.get(k)||[]),r]);roads.push(roadOf(k,s,plan.size,r))}
    for(const[c,l]of R)L.push(`- ${l.length>1?many(l.length)+'条':''}${ROAD[l[0].like]||'路'} ${c} 从那边过来：${ax(s)} ${l.map(r=>stretch(r)+(gate?.run===r?`（玩家从这条进来）`:'')).join('、')}。${l.length>1?'每条':''}往里至少再走 16 米，之后拐弯、合并、到头都由你定。`)
    for(const r of q.runs)if(r.kind==='water')L.push(`- ${ax(s)} ${stretch(r)} 是水 ${r.letter}（${r.to-r.from>40||r.deep>=80&&r.to-r.from>24?'大片的水：海、湖或者宽河':'一条河或者一道水'}），这边同一段也必须是水。`)
    const B=beds(q),dry=B.filter(b=>b.like!=='water');if(dry.length){const one=new Set(dry.map(b=>b.letter)).size===1;L.push(one?`- ${L.length?'其余':'整条边'}是${GROUND[dry[0].like]||'地'} ${dry[0].letter}。`:`- ${L.length?'其余的':'这条边的'}地面：${dry.map(b=>`${ax(s)} ${stretch(b)} ${GROUND[b.like]||'地'} ${b.letter}`).join('，')}。`)}
    const H=q.heights;if(!H)L.push('- 整条边都平，高 0。里面可以有坡有沟，靠边那一段程序会自动收平。');else{const v=[];for(let i=0;i<H.length;i+=16)v.push(num(H[i].toFixed(1)));L.push(`- 这条边有高低，从${upright(s)?'北到南':'西到东'}每 8 米一个数：${v.join(' ')}。边上的地程序会自动接到这个高度；里面的坡和沟由你写 hill、ridge，走势要跟它接得上：那边高的地方这边也从高处下来，别在边上陡然断掉。`)}
    L.push(q.runs.some(r=>r.kind==='road'||r.kind==='water')?'- 你自己的路和水只能在上面这几处过边，别处的离边 8 米以上就到头：那边没有东西接着，会齐齐断掉。':'- 那边没有路和水过来，你自己的也别伸到这条边上，离边 8 米以上就到头：不然会在那儿齐齐断掉。')
    T.push(`${NAMES[s]}边（${edge(s)}）外面就是${call(s)}，从${upright(s)?'北到南':'西到东'}要这样接上：\n${L.join('\n')}`)
    // in a corner two strips lie over each other: there the one along the other axis is only a cell deep, so that both borders keep their ground
    for(const b of B){const at=(a,e,deep)=>{const[[x0,z0],[x1,z1]]=into(s,plan.size,0,deep),L=upright(s)?[Math.min(x0,x1),a,Math.max(x0,x1),e]:[a,Math.min(z0,z1),e,Math.max(z0,z1)];if(e>a)fills.push(`fill(${js(b.letter)},${L.map(num).join(',')})`)};if(upright(s)){at(b.from,b.to,upto);continue}const lo=sides.w?-w/2+upto:-w/2,hi=sides.e?w/2-upto:w/2;at(b.from,Math.min(b.to,lo),4);at(Math.max(b.from,lo),Math.min(b.to,hi),upto);at(Math.max(b.from,hi),b.to,4)}}
  const rows=(L,n)=>{const o=[];for(let i=0;i<L.length;i+=n)o.push(L.slice(i,i+n).join(';'));return o};if(S.length)T.push(`铺完底色以后照抄这几行，边就接上了：\n${[...rows(grounds,2),...rows(fills,3),...rows(roads,2),...(gate?[`folk('@',{at:${js(gate.at)}})`]:[])].join('\n')}\n${gate?`玩家就从这里进来${roads.length?'，从这里要走得到上面每一条路':''}。`:'那边全是水，路接不过来：玩家从哪里上岸由你定，folk(\'@\',…) 放在那里。'}`)
  if(S.length)T.push(`${S.map(s=>`离${NAMES[s]}边 8 米以内（${upright(s)?'x':'z'} ${DIR[s][0]+DIR[s][1]>0?'大于':'小于'} ${num(DIR[s][0]*(w/2-8)+DIR[s][1]*(d/2-8))}）`).join('、')}不放有屋子的房子，路灯、树、摊子可以。`)
  if(free.length)T.push(`${free.map(s=>NAMES[s]).join('、')}${free.length>1?`${many(free.length)}边`:'边'}外面现在什么也没有，以后会接着造：让一两条路${S.some(s=>sides[s].runs.some(r=>r.kind==='water'))?'和水':''}自然通到边上，别用墙或一排房子封死，要紧的东西离边 ${Math.min(20,...free.map(s=>Math.floor((upright(s)?w:d)/4)))} 米以上。`)
  const seen=S.map(s=>{const L=plan.near.filter(n=>n.side===s),say=n=>`${n.name}（${ax(s)} ${n[ax(s)].join(' 到 ')}，高 ${n.high} 米）`,a=L.filter(n=>n.far<=8).map(say),b=L.filter(n=>n.far>8).map(n=>`${n.name}（${ax(s)} ${Math.round((n[ax(s)][0]+n[ax(s)][1])/2)}，离边 ${n.far} 米，高 ${n.high} 米）`);return a.length||b.length?`站在${NAMES[s]}边上往${NAMES[s]}看得见：${a.length?`贴着边的${list(a,14,n=>`，还有 ${n} 处`)}`:''}${a.length&&b.length?'；再过去是':''}${list(b,14,n=>`，还有 ${n} 处`)}。`:''}).filter(Boolean);if(seen.length)T.push(seen.join('\n')+'\n你这边的高低要跟它们接得上，别突然变样，也别照抄。')
  const M=Object.entries(plan.matters);if(M.length)T.push(`那边常用的料，要用就照抄：\n${M.map(([n,o])=>`matter(${js(n)},${js(o)})`).join('\n')}`)
  if(plan.names.length)T.push(`房子都起新名字，这些已经有了：${list(plan.names,300,n=>`，还有 ${n} 个（重了名核对时会说）`)}`)
  if(plan.folk?.length)T.push(`人也各有各的名字，边上已经住着：${list(plan.folk,300,n=>`，还有 ${n} 个`)}`)
  T.push(plan.wish?`造什么：玩家说：“${plan.wish}”`:`造什么：玩家没有说，由你定。想清楚${main?call(main):plan.world.title?`「${plan.world.title}」`:'那边'}的${NAMES[BACK[main]]||''}边本来会有什么，它靠那边什么、又给那边什么；要是另一种地方，不要再造一座一样的。`)
  const looks=[];for(const s of S){const p=(r,k)=>{const at=into(s,plan.size,(r.from+r.to)/2,2)[1];looks.push(`${num(at[0])},${num(at[1])},,.12,3`)},q=sides[s].runs,r=gate?.side===s?gate.run:q.find(r=>r.kind==='road'),a=q.filter(r=>r.kind==='water').sort((a,b)=>b.to-b.from-a.to+a.from)[0];if(r)p(r);if(a)p(a);if(!r&&!a&&q.length)p(q[q.length>>1])}
  T.push(`核对里以 border 开头的都要改好。${looks.length?`look 看得到边那边：至少看 ${looks.join(' 和 ')}，路和水要连成一条。`:''}\n这里要是有人住的地方，全都造好以后用 people 让人住下来。`);return T.join('\n\n')}
// what is said to whoever is sent to change a piece (id; '' the first place) that others lie beside; '' when there is nothing beside it
export function limitsOf(w,id='',root=path.join(path.dirname(fileURLToPath(import.meta.url)),'..')){const d=path.join(root,'worlds',w),here=q=>{try{const h=read(builtOf(partOf(d,q.id))).head;return[{id:q.id,at:q.at,size:h.size,title:h.title}]}catch{return[]}};let R=[],me=null;try{R=regionsOf(d)}catch{}const plan=()=>{try{const p=JSON.parse(fs.readFileSync(path.join(partOf(d,id),'plan.json'),'utf8'));return{id,at:p.at,size:p.size}}catch{return null}}
  if(id&&!R.some(r=>r.id===id)){me=plan();if(!me)return''}else if(!R.length)return'';const P=[{id:'',at:[0,0]},...R].flatMap(here);if(id)me=plan()||P.find(q=>q.id===id);else if(P[0]&&!P[0].id)me=P.slice(1).some(q=>over(q,P[0].at,P[0].size))?{...P[0],size:gridOf(P).first}:P[0];if(!me)return''
  const L=SIDES.flatMap(s=>{const k=upright(s)?0:1,u=1-k,q=P.find(q=>q.id!==me.id&&Math.abs(q.at[k]-DIR[s][k]*q.size[k]/2-me.at[k]-DIR[s][k]*me.size[k]/2)<.5&&Math.abs(q.at[u]-me.at[u])<(q.size[u]+me.size[u])/2-.01);return q?[`${NAMES[s]}边 ${k?'z':'x'}=${num(DIR[s][k]*me.size[k]/2)} 外面已经接着「${q.title||(q.id?q.id:'第一块地方')}」`]:[]})
  return L.length?`（这块地方的${L.join('，')}：地图大小必须还是 map(${me.size[0]/2},${me.size[1]/4})，${L.length>1?'这几条边':'这条边'} 12 米以内的路、水和高低不要动，房子也别伸出去。玩家要扩大，就告诉他走到边上去造新的一块。）`:''}
