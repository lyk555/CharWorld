// A world as it lies on disk: the first line is everything but the solids, the lines after it are the solids. Read line by line, so that no size is too big for one string.
import fs from 'fs'
const line=(b,a)=>{const e=b.indexOf(10,a);return e<0?b.length:e}
export function load(f){const b=fs.readFileSync(f);let e=line(b,0);const o=JSON.parse(b.toString('utf8',0,e));o.prims??=[];while(++e<b.length){const n=line(b,e);if(n>e)for(const p of JSON.parse(b.toString('utf8',e,n)))o.prims.push(p);e=n}return o}
// only what is known without the solids
export const headOf=b=>{const e=line(b,0);return[JSON.parse(b.toString('utf8',0,e)),b.subarray(Math.min(b.length,e+1))]}
export function head(f){const h=fs.openSync(f,'r'),L=[],b=Buffer.alloc(1<<18);try{for(;;){const n=fs.readSync(h,b);if(!n)break;const e=b.subarray(0,n).indexOf(10);L.push(Buffer.from(b.subarray(0,e<0?n:e)));if(e>=0)break}}finally{fs.closeSync(h)}return JSON.parse(Buffer.concat(L).toString('utf8'))}
