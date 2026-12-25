// worlds/<name>/world.js -> worlds/<name>/built.json, the data the engine shows.  node prepare.mjs <name>
import fs from 'fs';import os from 'os';import path from 'path';import {headOf} from './engine/file.mjs';import {spawn,spawnSync} from 'child_process';import {fileURLToPath} from 'url'
export const ROOT=path.dirname(fileURLToPath(import.meta.url)),dirOf=n=>path.join(ROOT,'worlds',n)
export const letters=()=>JSON.parse(fs.readFileSync(path.join(ROOT,'engine','letters.json'),'utf8'))
// the pictures of the letters a world needs
const glyphs=(o,L)=>{o.glyphs={};for(const c of new Set(o.people.map(p=>p.name||'').join('')+'你'))if(L[c])o.glyphs[c]=L[c].slice(0,2)}
const argsOf=(src,...more)=>[`--max-old-space-size=${Math.round(os.totalmem()/2e6)}`,'--permission',`--allow-fs-read=${path.join(ROOT,'engine')}`,`--allow-fs-read=${src}`,'--disallow-code-generation-from-strings',path.join(ROOT,'engine','build.mjs'),src,...more]
// what can be shown of a file that is still being written; null while there is nothing yet
// The solids go straight from the builder to the file: whoever draws the screen in the meantime is not kept waiting
export const sketch=(src,out,L)=>new Promise(ok=>{const p=spawn(process.execPath,argsOf(src,'--draft'),{stdio:['ignore','pipe','ignore'],windowsHide:true}),B=[];let o=null,to=null,bad=false;const fail=()=>{bad=true;to?.destroy();fs.rm(out,{force:true},()=>{});ok(null)}
  p.stdout.on('data',b=>{if(bad||to)return;const e=b.indexOf(10);if(e<0)return void B.push(b);B.push(b.subarray(0,e));try{o=JSON.parse(Buffer.concat(B).toString('utf8'))}catch{return fail()}if(o.error)return fail();glyphs(o,L);to=fs.createWriteStream(out);to.on('error',fail);to.on('close',()=>{if(!bad)ok(o)});to.write(JSON.stringify(o)+'\n');to.write(b.subarray(e+1));p.stdout.pipe(to)});p.on('error',fail);p.on('close',c=>{if(!bad&&(!to||c))fail()})})
export function prepare(name,force){const d=dirOf(name),src=path.join(d,'world.js'),out=path.join(d,'built.json');if(!fs.existsSync(src))return{error:`no ${src}`}
  const t=f=>fs.existsSync(f)?fs.statSync(f).mtimeMs:0,eng=Math.max(...['solid.mjs','melt.mjs','parts.mjs','build.mjs','letters.json'].map(f=>t(path.join(ROOT,'engine',f))));if(!force&&t(out)>Math.max(t(src),eng))return{path:out}
  const r=spawnSync(process.execPath,argsOf(src),{maxBuffer:Infinity});if(!r.stdout?.length)return{error:/heap|memory/i.test(String(r.stderr))?'this world needs more memory than the computer gives it: is something put again and again without end?':(String(r.stderr)||String(r.error)).slice(0,1500)}
  const[o,rest]=headOf(r.stdout);if(o.error)return{error:o.error};glyphs(o,letters())
  fs.writeFileSync(path.join(d,'about.json'),JSON.stringify({title:o.title,about:o.about,houses:o.halls.filter(h=>h.name).length,people:o.people.filter(p=>p.c!=='@').length,open:o.people.some(p=>p.c==='@')&&o.count>0}))
  fs.writeFileSync(out+'.new',JSON.stringify(o)+'\n');fs.appendFileSync(out+'.new',rest);fs.renameSync(out+'.new',out);return{path:out,notes:o.notes,solids:o.count}}
if(process.argv[1]===fileURLToPath(import.meta.url))console.log(prepare(process.argv[2],true))
