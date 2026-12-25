// What the world of the residents (life/host) asks of a built world: where the floors are, what stands where, what things are made of.
// One question a line on its input, one answer on its output: how many bytes, then the bytes. Everything is worked out only when it is asked for.
//   CHARWORLD=<built.json> node engine/ground.mjs
import fs from 'fs';import readline from 'readline'
const {B,NT,TILE,D,edge,around,kindAt}=await import('./world.mjs'),{heightAt}=await import('./melt.mjs'),{squareAt,floorAt,raise}=await import('./nav.mjs'),{prims,halls,rooms,marks,flames,lights,items}=await import('./solid.mjs'),{surfaces}=await import('./cut.mjs')
const out=b=>{const n=Buffer.alloc(4);n.writeInt32LE(b.length);let a=Buffer.concat([n,b]);for(let i=0;i<a.length;)i+=fs.writeSync(1,a,i)},json=o=>out(Buffer.from(JSON.stringify(o)))
// the box round everything that belongs to a hall
const boxes=()=>{const L=halls.map(()=>[1e9,1e9,1e9,-1e9,-1e9,-1e9]);for(const p of prims){const b=L[(p.g||0)-1];if(b)for(let k=0;k<3;k++){if(p.bb[k]<b[k])b[k]=p.bb[k];if(p.bb[k+3]>b[k+3])b[k+3]=p.bb[k+3]}}return L.map(b=>b[0]>1e8?null:b.map(v=>+v.toFixed(2)))}
const ASK={
  about:()=>{const b=boxes();json({title:D.title,about:D.about,size:D.size,half:B,tiles:NT,tile:TILE,edge,halls:halls.map((h,i)=>({name:h.name||h.c||'',said:!!h.name&&!(h.name===h.c&&[...h.name].length===1),x:h.x,y:h.y,z:h.z,box:b[i]})),rooms:rooms.map(r=>({name:r.name,g:r.g,x:r.x,y:r.y,z:r.z,C:r.C,S:r.S,hw:r.hw,hd:r.hd,h:r.h})),marks,goods:items.filter(i=>i.t==='good').map(i=>({id:i.id,kind:i.kind,g:i.g,p:i.p})),people:D.people.map(p=>({name:p.name||'',about:p.about||'',me:p.c==='@',x:p.x,z:p.z,y:p.y??null})),flames,solids:prims.length})},
  // how many floors; each: the height at every quarter metre (-99 none), and what cannot be stood on
  tile:([x,z])=>{const t=squareAt(x,z),n=Buffer.alloc(4);n.writeInt32LE(t.lay.length);out(Buffer.concat([n,...t.lay.flatMap((h,l)=>[Buffer.from(h.buffer,h.byteOffset,h.byteLength),Buffer.from(t.bad[l].buffer,t.bad[l].byteOffset,t.bad[l].byteLength)])]))},
  // everything there as triangles, with what each is made of (engine/cut.mjs)
  solids:q=>out(surfaces(q)),
  // a metre a side, row by row: 1 where there is open water with nothing standing in it or low over it
  water:([x0,z0,w,d])=>{const b=Buffer.alloc(w*d);for(let j=0;j<d;j++)for(let i=0;i<w;i++){const x=x0+i+.5,z=z0+j+.5;b[j*w+i]=Math.abs(x)<B&&Math.abs(z)<B&&kindAt(x,z)==='~'&&!(D.land&&heightAt(x,z)>-.3)?1:0}
    for(const i of around(x0,z0,x0+w,z0+d)){const q=prims[i].bb;if(q[4]<-.6||q[1]>3)continue;for(let z=Math.max(0,Math.floor(q[2]-z0));z<Math.min(d,q[5]-z0);z++)for(let x=Math.max(0,Math.floor(q[0]-x0));x<Math.min(w,q[3]-x0);x++)b[z*w+x]=0}out(b)},
  // a house one of them built stands there from now on (engine/nav.mjs raise)
  raise:([id,o])=>{raise(id,o);out(Buffer.alloc(0))},
  floor:([x,z,y])=>json(floorAt(x,z,y??0))}
readline.createInterface({input:process.stdin}).on('line',l=>{try{const q=JSON.parse(l);for(const k in q)ASK[k](q[k])}catch(e){json({error:String(e.stack||e)})}}).on('close',()=>process.exit(0))
