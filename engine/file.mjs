// A world as it lies on disk (engine/blocks.mjs): its head and its index in built.json, what stands there in blocks, each a file in the folder blocks beside it, or, of a
// world that is still being written, one after another behind the index. (What was built before there were blocks has all its solids behind the head.)
// The blocks of a region stay where it was built, in regions/<id>/blocks: nothing is there twice.
import fs from 'fs';import path from 'path';import {join,split,KINDS} from './blocks.mjs'
const line=(b,a)=>{const e=b.indexOf(10,a);return e<0?b.length:e}
// a file, or what a builder said, taken into its head, its index, and where the blocks begin
export function parts(b){let e=line(b,0);const head=JSON.parse(b.toString('utf8',0,e)),index=Object.fromEntries(KINDS.map(k=>[k,[]]));if(!head.blocks)return{head,index:null,at:e+1};for(let i=0;i<head.index;i++){const n=line(b,++e);for(const[k,L]of Object.entries(JSON.parse(b.toString('utf8',e,n))))for(const v of L)index[k].push(v);e=n}return{head,index,at:Math.min(b.length,e+1)}}
function old(o,b,at){o.prims??=[];for(let e=at;e<b.length;){const n=line(b,e);if(n>e)for(const p of JSON.parse(b.toString('utf8',e,n)))o.prims.push(p);e=n+1}return o}
// a world to be read block by block. read(i, from, to): bytes of its block i; later(i, from, to, then): the same without waiting for the disk
export function open(f){const b=fs.readFileSync(f),{head,index,at}=parts(b);if(!index){const{head,index,texts}=split(old(parts(b).head,b,at)),B=texts.map(t=>Buffer.from(t.join('')));return{head,index,read:(i,a,e)=>B[i].subarray(a,e)}}
  const store=head.store||path.join(path.dirname(f),'blocks'),name=i=>{const{h,r}=head.blocks[i];return path.join(r?path.join(store,'..','regions',head.regions[r].id,'blocks'):store,h+'.json')},here=[];if(head.inline){let a=at;for(const q of head.blocks)if(q.r)here.push(-1);else{here.push(a);a+=q.bytes}}
  const part=(h,a,e)=>{const r=Buffer.allocUnsafe(e-a);let n=0;while(n<r.length){const k=fs.readSync(h,r,n,r.length-n,a+n);if(!k)break;n+=k}return r}
  const read=(i,a,e)=>{if(here[i]>=0)return b.subarray(here[i]+a,here[i]+e);const h=fs.openSync(name(i),'r');try{return part(h,a,e)}finally{fs.closeSync(h)}}
  return{head,index,read,later:(i,a,e,then)=>{if(here[i]>=0)return then(read(i,a,e));fs.open(name(i),'r',(bad,h)=>{if(bad)return then(null);const r=Buffer.allocUnsafe(e-a);fs.read(h,r,0,r.length,a,(bad,n)=>{fs.close(h,()=>{});then(bad||n<r.length?null:r)})})}}}
// the whole of it at once
export function load(f){const b=fs.readFileSync(f),{head,index,at}=parts(b);if(!index)return old(head,b,at);const{store,inline,...h}=head,w=open(f);return join(h,index,(q,i)=>w.read(i,0,q.bytes))}
// only what is known without the solids
export function head(f){const h=fs.openSync(f,'r'),L=[],b=Buffer.alloc(1<<18);try{for(;;){const n=fs.readSync(h,b);if(!n)break;const e=b.subarray(0,n).indexOf(10);L.push(Buffer.from(b.subarray(0,e<0?n:e)));if(e>=0)break}}finally{fs.closeSync(h)}return JSON.parse(Buffer.concat(L).toString('utf8'))}
// a version of a world to be shown while the next one is built: its head and index, which say where the blocks lie (they are never written over)
export function snapshot(f,to){const b=fs.readFileSync(f);fs.writeFileSync(to,Buffer.concat([Buffer.from(`{"store":${JSON.stringify(path.resolve(path.dirname(f),'blocks'))},`),b.subarray(1)]))}
