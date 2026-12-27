// node life/words.mjs            the words of an English world (life/content/Tongue/en.json) against what the code says: what has no English yet, what nobody says
//                                any more, English that leaves out something it is given, and Chinese that goes past Tongue. Ends with 1 when there is any.
// node life/words.mjs --missing  what has no English, as {"中文":""}, with where it is said, to fill in
// node life/words.mjs --all      everything that is said, likewise
import fs from 'node:fs'
import path from 'node:path'
import {fileURLToPath} from 'node:url'
const here=path.dirname(fileURLToPath(import.meta.url)),TABLE=path.join(here,'content','Tongue','en.json')
// what a player or a resident never reads (the tables of a trial, the stand-in for a model), and what is only looked for in the words of a Chinese world
const NOT=/[\\/](LifeNumbers|MindTables|MindExam|MindLog|MindModel|MindCard|HouseLook|Tongue|Names)\.cs$|host[\\/]Program\.cs$/
const BARE=/static readonly string\[\] (KinWords|SpouseWords|ParentWords|WomanEnds|WomanWords|FamilyEnds|AskWords|TellWords)|BoysWords|string Names =>|const string names|case "|\.(Contains|StartsWith|EndsWith|Replace|TrimEnd|Trim|IndexOf|Count|Split)\(|[!=]= ?["'(]|\? "(阿|礼拜日)"|Tongue\.English \?|: "我"|text\.Replace|SnowNamed|(taken\(|add\(|error\()[^\n]*'life\.|-- /
const han=/[\u3000-\u303f\u4e00-\u9fff\uff00-\uffef]/
const files=[];for(const d of ['src','host'])for(const f of fs.readdirSync(path.join(here,d),{recursive:true}))if(/\.cs$/.test(f)&&!/(^|[\\/])(obj|bin)[\\/]/.test(f)&&(d==='host'||/GenerationGame\.World/.test(f)))files.push(path.join(here,d,f))
const un=s=>s.replace(/\\(u[0-9a-fA-F]{4}|.)/g,(m,c)=>c[0]==='u'?String.fromCharCode(parseInt(c.slice(1),16)):({n:'\n',t:'\t',r:'\r','0':'\0'})[c]??c)
// past a string that begins at i (its quote), to after its end; holes of an interpolated one looked into
function past(s,i,holes){let j=i+1;while(j<s.length){const c=s[j];if(c==='\\'){j+=2;continue}if(c==='"')return j+1;if(holes&&c==='{'){if(s[j+1]==='{'){j+=2;continue}j=hole(s,j).end;continue}if(holes&&c==='}'&&s[j+1]==='}'){j+=2;continue}j++}return j}
// a hole that begins at i: where it ends, and what follows its expression (",8", ":0.#")
function hole(s,i){let d=0,j=i+1,cut=-1;while(j<s.length){const c=s[j];if(c==='$'&&s[j+1]==='"'){j=past(s,j+1,true);continue}if(c==='"'){j=past(s,j,false);continue}if(c==="'"){j+=s[j+1]==='\\'?4:3;continue}if('([{'.includes(c))d++;else if(c==='}'&&d===0)return{end:j+1,tail:cut<0?'':s.slice(cut,j)};else if(')]}'.includes(c))d--;else if((c===':'||c===',')&&d===0&&cut<0)cut=j;j++}throw new Error('a hole that does not end')}
const said=new Map(),bare=[]
for(const f of files){
  const s=fs.readFileSync(f,'utf8').replace(/\r\n/g,'\n'),at=i=>`${path.relative(path.join(here,'..'),f).replace(/\\/g,'/')}:${s.slice(0,i).split('\n').length}`,covered=[]
  for(const m of s.matchAll(/Tongue\.([SF])\((\$?)"/g)){
    const q=m.index+m[0].length-1;let key,end
    if(m[1]==='S'){end=past(s,q,false);key=un(s.slice(q+1,end-1));covered.push([q,end])}
    else{let j=q+1,n=0,lit=j;key='';while(s[j]!=='"'){if(s[j]==='\\'){j+=2;continue}if(s[j]==='{'&&s[j+1]!=='{'){key+=un(s.slice(lit,j));covered.push([lit,j]);const h=hole(s,j);key+=`{${n++}${h.tail}}`;j=lit=h.end;continue}j+=(s[j]==='{'||s[j]==='}')?2:1}key+=un(s.slice(lit,j));covered.push([lit,j]);end=j+1}
    const sense=/^,\s*"([a-z ]+)"\)/.exec(s.slice(end));if(sense)key+='¦'+sense[1]
    said.set(key,[...(said.get(key)||[]),at(m.index)])}
  if(NOT.test(f))continue
  // Chinese outside Tongue: every literal that is in none of those
  const code=s.replace(/public static class LifeFireLog[\s\S]*$/,c=>c.replace(/[^\n]/g,' ')).replace(/\/\/[^\n]*/g,c=>c.startsWith('///')||!/"/.test(c)?' '.repeat(c.length):c)
  for(const m of code.matchAll(/[\u3000-\u303f\u4e00-\u9fff\uff00-\uffef]+/g)){if(covered.some(([a,b])=>m.index>=a&&m.index<b))continue;const a=code.lastIndexOf('\n',m.index)+1,b=code.indexOf('\n',m.index),line=code.slice(a,b);if(/^\s*(\/\/|\*)/.test(line)||BARE.test(line))continue;bare.push(`${at(m.index)}  ${line.trim().slice(0,150)}`)}}
const mode=process.argv[2],table=fs.existsSync(TABLE)?JSON.parse(fs.readFileSync(TABLE,'utf8')):{}
const missing=[...said].filter(([k])=>!(k in table))
if(mode==='--missing'||mode==='--all'){for(const[k,w]of mode==='--all'?said:missing)console.log(JSON.stringify(k)+'\t'+[...new Set(w)].join(' '));process.exit(0)}
const holes=s=>new Set([...s.replace(/\{\{|\}\}/g,'').matchAll(/\{(\d+)/g)].map(m=>m[1])),wrong=[]
for(const[k,v]of Object.entries(table)){if(!said.has(k))continue;const a=holes(k),b=holes(v);for(const n of b)if(!a.has(n))wrong.push(`{${n}} is not given: ${k} → ${v}`);for(const n of a)if(!b.has(n))wrong.push(`leaves out {${n}}: ${k} → ${v}`);if(han.test(v.replace(/\{[^}]*\}/g,'')))wrong.push(`Chinese in the English: ${k} → ${v}`)}
const old=Object.keys(table).filter(k=>!said.has(k)),show=(t,l)=>{if(l.length)console.log(`${t}: ${l.length}\n  ${l.slice(0,40).join('\n  ')}${l.length>40?'\n  …':''}`)}
show('no English',missing.map(([k,w])=>`${JSON.stringify(k)}  ${w[0]}`));show('said no more',old);show('not right',wrong);show('past Tongue',[...new Set(bare)])
console.log(`${said.size} said, ${Object.keys(table).length} in English`);process.exit(missing.length+old.length+wrong.length+bare.length?1:0)
