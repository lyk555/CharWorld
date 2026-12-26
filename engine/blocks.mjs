// A built world in blocks of 64 metres a side, each a file of its own under the print of what is in it: a block that has not changed is not written again, two
// versions of a world share what is the same in both, and what lies far away need not be read (engine/world.mjs reads them as they are wanted, and lets them go).
// A world may be written in several regions (worlds/<name>/regions/<id>/world.js), each built by itself in its own metres; here they are laid beside one another.
//
// built.json: a line with the head, then the index, `index` lines of it, each {one of KINDS: [some thousands of them]}: every hall, room, mark, lamp, flame and thing of the
// world, in the order they were made. They are light and always at hand. The solids are heavy, and only they lie in the blocks.
// The head: title, size, map, people, …, and
//   halls    the buildings with a name, for whoever only asks what stands there
//   low      how deep the land goes: what is melted is cut into bricks down to there
//   blocks   [{h: print, r: which region (none: 0), at: [i, j] in blocks, n: how many solids, box: how far they reach, cells: [i, j, lowest, highest, …] of each square of 16 metres they reach into,
//             bytes, lines: [[bytes, how many solids with every brick counted, how large the least of them is], …], halls, src: which halls and which lines of `from` its solids name, more: [solid, how many bricks more than one it is cut into, …]}]
//   runs     in what order the solids of the blocks lie in the whole: [block, how many, block, how many, …]
//   regions  when there is more than one, the first with id '' and at [0, 0]: [{id, at: [x, z], size, low, m: {name of a matter: what it is called here}, title, of: [when what was built of it was written, how long it is],
//             start: where whoever plays begins there (or null), say: {letter of its map: the letter here}}]; span: [x0, z0, x1, z1], how far they reach together (the map itself reaches as far on the other side)
//   land     the land as engine/melt.mjs packs it, or with regions {list: [{…land, at} or, where one has none, {at, w, d, q, flat: 1}], q}
// A block: lines of [[which solid of the block, …], [solid, …]], the large ones first, so that whoever looks from far off need read no more than the beginning.
// In it g counts the block's own halls from 1 (0: nobody's), src its own lines from 1; everything in its region's metres.
// In the index a hall has the box round all that belongs to it, a good where it lies (at: [block, line, from which solid of the line, how many]), how high and how deep it is;
// both have `own` when they came with another region than the first: where they are in its own metres, by which its residents know them.
import {createHash} from 'crypto';import {bricks} from './melt.mjs'
export const SIDE=64,CELL=16,KINDS=['halls','rooms','marks','lights','flames','items'];const MANY=256,LONG=4000
const none=()=>[1e9,1e9,1e9,-1e9,-1e9,-1e9],round=(b,q)=>{for(let k=0;k<3;k++){if(q[k]<b[k])b[k]=q[k];if(q[k+3]>b[k+3])b[k+3]=q[k+3]}},across=b=>Math.hypot(b[3]-b[0],b[4]-b[1],b[5]-b[2]),there=b=>b[0]<1e8?b:undefined
// how deep a land goes, as engine/melt.mjs lays it out
const lowOf=D=>{if(!D)return 0;const raw=Uint8Array.from(Buffer.from(D.h,'base64')).buffer;let v=0;for(const q of D.tall?new Float32Array(raw):new Int16Array(raw))if(q<v)v=q;return v/200}
export const indexOf_=I=>{const L=[];for(const k of KINDS)for(let i=0;i<I[k].length;i+=LONG)L.push(JSON.stringify({[k]:I[k].slice(i,i+LONG)})+'\n');return L}
// ---- taking apart. o: a world as it was built, with all its solids; what comes back: its head, its index, and the lines of each of its blocks
export function split(o){const{prims,from,halls,rooms,marks,lights,flames,items,...rest}=o,blocks=[],by=new Map(),runs=[],low=lowOf(o.land)
  const at=(x,z)=>{const i=Math.floor(x/SIDE),j=Math.floor(z/SIDE),k=i+','+j;let b=by.get(k);if(b===undefined){by.set(k,b=blocks.length);blocks.push({at:[i,j],prims:[],sizes:[],halls:[],src:[],hallOf:new Map(),srcOf:new Map(),ones:new Map(),more:[],box:none(),cells:new Map(),bricks:new Map()})}return b}
  // whatever belongs to a hall lies where the hall does, however far it reaches; what is nobody's where it is itself
  const home=halls.map(h=>at(h.x,h.z)),boxes=halls.map(none)
  // a thing one can take up is not torn from its solids: they lie one behind the other, in one line
  const taken=new Map(),goods=items.filter(i=>i.t==='good');for(const i of goods)for(let k=i.a;k<i.b;k++)taken.set(k,i)
  // nor is what one word made: a fence stays whole, though it goes from one block into the next
  const said=new Map(),alone=(p,i)=>{const t=taken.get(i);if(t)return at(t.p[0],t.p[2]);let n=said.get(p.one);if(n===undefined){n=at((p.bb[0]+p.bb[3])/2,(p.bb[2]+p.bb[5])/2);if(p.one)said.set(p.one,n)}return n}
  const small=(M,v,L)=>{let k=M.get(v);if(!k){M.set(v,k=M.size+1);L?.push(v)}return k},where=new Int32Array(prims.length),reach=new Map(goods.map(i=>[i,none()]))
  prims.forEach((p,i)=>{const{id,g,src,one,bits,...q}=p,n=g?home[g-1]:alone(p,i),b=blocks[n],full=none();const cell=q=>{for(let x=Math.floor(q[0]/CELL);x*CELL<=q[3];x++)for(let z=Math.floor(q[2]/CELL);z*CELL<=q[5];z++){const k=x+','+z,c=b.cells.get(k);if(!c)b.cells.set(k,[x,z,q[1],q[4]]);else{if(q[1]<c[2])c[2]=q[1];if(q[4]>c[3])c[3]=q[4]}}}
    if(p.k===3){const L=bricks(p,low);for(const c of L){round(full,c.bb);cell(c.bb)}if(L.length!==1){b.more.push(b.prims.length,L.length-1);b.bricks.set(b.prims.length,L.length)}}else{round(full,p.bb);cell(p.bb)}
    round(b.box,full);if(g)round(boxes[g-1],full);const t=taken.get(i);if(t)round(reach.get(t),full);q.g=g?small(b.hallOf,g,b.halls):0;if(src)q.src=small(b.srcOf,src,b.src);if(one)q.one=small(b.ones,one);if(bits){const L=new Map();q.bits=bits.map(t=>({...t,g:small(L,t.g)}))}
    b.sizes.push(across(p.bb));where[i]=b.prims.push(q)-1;if(runs.length&&runs[runs.length-2]===n)runs[runs.length-1]++;else runs.push(n,1)})
  const lie=new Map(),texts=blocks.map((b,n)=>{const units=[],mine=new Map();b.prims.forEach((_,i)=>mine.set(i,null));for(const i of goods)if(i.b>i.a&&(i.g?home[i.g-1]:at(i.p[0],i.p[2]))===n)for(let k=i.a;k<i.b;k++)mine.set(where[k],i)
    let was=null;for(const[i,t]of mine){if(t&&t===was)units.at(-1).L.push(i);else units.push({L:[i],t});was=t}for(const u of units)u.size=Math.max(-3,Math.min(12,Math.floor(Math.log2(Math.max(...u.L.map(i=>b.sizes[i]),.01)))))
    units.sort((a,b)=>b.size-a.size||a.L[0]-b.L[0]);const lines=[];let l=null;for(const u of units){if(!l||l.size!==u.size&&l.L.length>=MANY/4||l.L.length+u.L.length>MANY)lines.push(l={L:[],size:u.size});l.size=u.size;if(u.t)lie.set(u.t,[n,lines.length-1,l.L.length,u.L.length]);l.L.push(...u.L)}
    b.lines=lines.map(l=>[0,l.L.reduce((n,i)=>n+(b.bricks.get(i)??1),0),2**l.size]);return lines.map((l,k)=>{const t=JSON.stringify([l.L,l.L.map(i=>b.prims[i])])+'\n';b.lines[k][0]=Buffer.byteLength(t);return t})})
  const index={halls:halls.map((h,i)=>({...h,box:there(boxes[i])})),rooms,marks,lights,flames,items:items.map(i=>{if(i.t!=='good')return i;const{a,b,...q}=i,B=reach.get(i);return{...q,at:lie.get(i)||[0,0,0,0],high:B[4]-i.p[1],deep:Math.min(.8,Math.max(B[3]-B[0],B[5]-B[2]))}})}
  const lines=indexOf_(index);return{head:{...rest,index:lines.length,halls:halls.filter(h=>h.name).map(({name,x,y,z})=>({name,x,y,z})),low,from,count:prims.length,runs,blocks:blocks.map((b,i)=>{const s=createHash('sha256');let bytes=0;texts[i].forEach((t,k)=>{s.update(t);bytes+=b.lines[k][0]});return{h:s.digest('hex').slice(0,24),at:b.at,n:b.prims.length,box:there(b.box),cells:[...b.cells.values()].flatMap(([x,z,lo,hi])=>[x,z,Math.floor(lo*10)/10,Math.ceil(hi*10)/10]),bytes,lines:b.lines,halls:b.halls,src:b.src,more:b.more}})},index,lines,texts}}
// ---- one line of a block, as it is in the whole: its solids with the halls, the lines and the metres of the world
export function solidsOf(head,b,text){const[L,P]=JSON.parse(text),r=b.r?head.regions[b.r]:null,named=r&&Object.keys(r.m).length;for(const p of P){if(p.g)p.g=b.halls[p.g-1];if(p.src)p.src=b.src[p.src-1];if(!r)continue
    const[X,Z]=r.at,call=q=>{if(r.m[q.m]!==undefined)q.m=r.m[q.m];if(r.m[q.m2]!==undefined)q.m2=r.m[q.m2]};p.ox+=X;p.oz+=Z;p.bb[0]+=X;p.bb[2]+=Z;p.bb[3]+=X;p.bb[5]+=Z;if(named){call(p);for(const q of p.holes||[])call(q);for(const q of p.bits||[])call(q)}}return[L,P]}
// the whole world with all its solids, in the order they were made: for whoever goes through all of it (see.mjs check). read(block, which): the bytes of a block
export function join(head,index,read){const{blocks,runs,low,index:_,regions,...o}=head,first=blocks.map(()=>[]);let n=0;for(let i=0;i<runs.length;i+=2)for(let c=runs[i+1];c--;)first[runs[i]].push(n++);o.prims=Array(n);if(regions)o.regions=regions
  const lines=blocks.map((b,i)=>{const t=read(b,i);let a=0;return b.lines.map(([bytes])=>{const[L,P]=solidsOf(head,b,t.toString('utf8',a,a+=bytes));L.forEach((k,j)=>{o.prims[first[i][k]]=P[j]});return L})})
  for(const k of KINDS)o[k]=index[k];o.halls=index.halls.map(({box,...h})=>h);o.items=index.items.map(i=>{if(i.t!=='good')return i;const{at:[b,l,k,n],high,deep,...q}=i,a=n?first[b][lines[b][l][k]]:0;return{...q,a,b:a+n}});return o}
// ---- regions side by side. L: [{id, at: [x, z], head, index}], the first the one the world began with, whose middle stays the middle of the whole
const same=(a,b)=>JSON.stringify(a)===JSON.stringify(b),PLAIN={',':'grass',':':'paving','.':'earth','~':'water'}
export function merge(L){if(L.length===1)return{head:L[0].head,index:L[0].index};const[first]=L,o={...first.head,people:[],notes:[],halls:[],from:[null],MT:{...first.head.MT},grounds:{...first.head.grounds},blocks:[],runs:[],count:0,regions:[]},I=Object.fromEntries(KINDS.map(k=>[k,[]])),lands=[],drawn=new Set()
  // the map is made wide enough on both sides, for its middle must not move
  const reach=k=>Math.max(...L.map(q=>Math.abs(q.at[k])+q.head.size[k]/2)),[w,d]=first.head.size,cols=w/2+2*Math.max(0,Math.ceil((reach(0)-w/2)/2)),rows=d/4+2*Math.max(0,Math.ceil((reach(1)-d/2)/4)),say={};o.size=[cols*2,rows*4];o.span=[0,1,2,3].map(i=>(i<2?Math.min:Math.max)(...L.map(q=>q.at[i&1]+(i<2?-.5:.5)*q.head.size[i&1])))
  L.forEach(({id,at,head:h,index,of},r)=>{const m={},[X,Z]=at,box=b=>b&&[b[0]+X,b[1],b[2]+Z,b[3]+X,b[4],b[5]+Z],to=p=>[p[0]+X,p[1],p[2]+Z],foot=p=>p?[p.x+X,p.z+Z]:null;for(const[k,v]of Object.entries(h.MT)){if(r&&o.MT[k]!==undefined&&!same(o.MT[k],v)){m[k]=`${k}~${id}`;o.MT[m[k]]=v}else o.MT[k]=v}
    // a letter may be one ground here and another there, or only a mark on somebody's map: then the later region's ground gets a letter that nobody writes
    const s=say[r]={},mine=new Set(h.rows.join('')),free=v=>{let n=0xe000,c;while(o.grounds[c=String.fromCharCode(n)]&&!same(o.grounds[c],v))n++;o.grounds[c]=v;return c}
    if(r){for(const[k,v]of Object.entries(h.grounds))if(o.grounds[k]?same(o.grounds[k],v):!PLAIN[k]&&!drawn.has(k))o.grounds[k]=v;else s[k]=free(v);for(const k of mine)if(!h.grounds[k]&&o.grounds[k])s[k]=PLAIN[k]?free({like:PLAIN[k]}):' '}for(const k of mine)if(!o.grounds[k])drawn.add(k)
    const B=o.blocks.length,F=o.from.length-1,G=I.halls.length;o.regions.push({id,at,size:h.size,low:h.low,m,matters:Object.keys(h.MT).map(k=>m[k]??k),title:h.title,of,start:foot(h.people.find(p=>p.c==='@')),say:s});for(const f of h.from.slice(1))o.from.push(f);for(const b of h.blocks)o.blocks.push(r?{...b,r,box:box(b.box),halls:b.halls.map(v=>v+G),src:b.src.map(v=>v+F)}:b)
    for(let i=0;i<h.runs.length;i+=2)o.runs.push(h.runs[i]+B,h.runs[i+1]);for(const p of h.halls)o.halls.push({...p,x:p.x+X,z:p.z+Z});for(const p of h.people)if(!r)o.people.push(p);else if(p.c!=='@')o.people.push({...p,region:id,c:`${id}.${p.c}`,x:p.x+X,z:p.z+Z})
    const own=v=>v.g?{...v,g:v.g+G}:{...v};for(const v of index.halls)I.halls.push(r?{...v,x:v.x+X,z:v.z+Z,box:box(v.box),r:id,own:[v.x,v.z]}:v);for(const v of index.rooms)I.rooms.push(r?{...own(v),x:v.x+X,z:v.z+Z}:v);for(const v of index.marks)I.marks.push(r?{...own(v),p:to(v.p),...(v.out?{out:to(v.out)}:{}),...(v.in?{in:to(v.in)}:{})}:v)
    for(const k of['lights','flames','items'])for(const v of index[k])I[k].push(r?{...own(v),p:to(v.p),...(v.at?{at:[v.at[0]+B,...v.at.slice(1)],own:[v.p[0],v.p[2]]}:{})}:v)
    for(const n of h.notes)o.notes.push(r?`${id}: ${n}`:n);o.count+=h.count;lands.push(h.land?{...h.land,at,cliff:m[h.land.cliff]??h.land.cliff}:{at,w:h.size[0]*2+1,d:h.size[1]*2+1,q:2,flat:1})})
  L.forEach((q,r)=>{if(r)for(const n of new Set(q.head.halls.map(h=>h.name)))if(L.slice(0,r).some(p=>p.head.halls.some(h=>h.name===n)))o.notes.push(`${q.id}: there is another ${n} in this world already; give this one a name of its own`)
    for(const p of L.slice(0,r))if([0,1].every(k=>Math.abs(q.at[k]-p.at[k])<(q.head.size[k]+p.head.size[k])/2-.01))o.notes.push(`${q.id}: lies over ${p.id||'the first region'}`)})
  // the ground of each spot is that of the region it lies in; between regions and past them that of the nearest, as it is past the edge of a map
  const S=L.map(({at,head:h},r)=>({r,at,h:h.size.map(v=>v/2),R:h.rows,C:h.rows[0].length}));o.rows=Array.from({length:rows},(_,j)=>{const z=(j-(rows-1)/2)*4;let l='';for(let i=0;i<cols;i++){const x=(i-(cols-1)/2)*2;let b=null,e=1e18;for(const q of S){const v=Math.max(0,Math.abs(x-q.at[0])-q.h[0])**2+Math.max(0,Math.abs(z-q.at[1])-q.h[1])**2;if(v<e){e=v;b=q}}
      const c=Math.max(0,Math.min(b.C-1,Math.round((x-b.at[0])/2+(b.C-1)/2))),k=Math.max(0,Math.min(b.R.length-1,Math.round((z-b.at[1])/4+(b.R.length-1)/2))),ch=b.R[k][c];l+=say[b.r][ch]??ch}return l})
  delete o.land;if(lands.some(l=>!l.flat))o.land={list:lands,q:lands[0].q||2};const lines=indexOf_(I);o.index=lines.length;return{head:o,index:I,lines}}
