// Has everything the interface says its English? The Chinese stays in the code, as zh('…') or zh`…` (engine/tongue.mjs); the English is in engine/en.json.
// node words.mjs           what has none yet, what is no longer said, what has other {numbers} than the Chinese, and Chinese that is not said through zh
// What is said to the models and what a world is written in is no matter of the interface: those files or lines are left out below.
import fs from 'fs'
const FILES=['main','ui','pages','talk','screen','panel','face','stage','engine/town','engine/play','engine/soar','engine/game','engine/grow','engine/mark'].map(f=>f+'.mjs')
// Chinese that is meant to stay: orders for the builder and what it is answered, each language's own name, marks that stand for themselves
const STAYS=[/^这一块上次停在一半/,/^玩家说/,/^；$/,/^（这个世界现在/,/^界面：中文$/,/^菜单、按键/,/^新世界：中文$/,/^以后新造的世界/,/^，。、；：！？）》”’$/,/^你$/],TOLD='export function told()' // (the end of engine/mark.mjs: what the builder is told of the spot)
const han=/[\u3001-\u303f\u4e00-\u9fff\uff01-\uff60]/,file=f=>new URL(f,import.meta.url)
const plain=s=>s.replace(/\\(u[0-9a-fA-F]{4}|x[0-9a-fA-F]{2}|[\s\S])/g,(m,c)=>c.length>1?String.fromCharCode(parseInt(c.slice(1),16)):({n:'\n',t:'\t',r:'\r'})[c]??c)
// the strings of a piece of JavaScript, with those in the holes of others; comments and regular expressions are passed over
function strings(s){const out=[];function code(i,close){let last='',deep=0;while(i<s.length){const c=s[i]
    if(c==='/'&&s[i+1]==='/'){while(i<s.length&&s[i]!=='\n')i++;continue}
    if(c==='/'&&s[i+1]==='*'){i=s.indexOf('*/',i)+2;continue}
    if(c==='/'&&(last===''||/[(,=:[!&|?{};+\-*%~^<>]/.test(last)||/(^|[^\w$.])(return|typeof|case|of|in)$/.test(s.slice(Math.max(0,i-12),i).trimEnd()))){let set=false;for(i++;s[i]!=='/'||set;i++)if(s[i]==='\\')i++;else if(s[i]==='[')set=true;else if(s[i]===']')set=false;i++;while(/[a-z]/.test(s[i]))i++;last=')';continue}
    if(c==="'"||c==='"'){let j=i+1;while(s[j]!==c)j+=s[j]==='\\'?2:1;out.push({at:i,end:j+1,key:plain(s.slice(i+1,j)),said:s.slice(i-3,i)==='zh('&&s[j+1]===')'});i=j+1;last=')';continue}
    if(c==='`'){const e={at:i,said:s.slice(i-2,i)==='zh'};out.push(e);let j=i+1,from=j,key='',n=0;while(s[j]!=='`'){if(s[j]==='\\'){j+=2;continue}if(s[j]==='$'&&s[j+1]==='{'){key+=plain(s.slice(from,j))+`{${n++}}`;j=from=code(j+2,'}')+1;continue}j++}e.key=key+plain(s.slice(from,j));e.end=j+1;i=j+1;last=')';continue}
    if('([{'.includes(c))deep++;else if(')]}'.includes(c)){if(!deep&&c===close)return i;deep--}if(!/\s/.test(c))last=c;i++}return i}
  code(0,'');return out}
const EN=JSON.parse(fs.readFileSync(file('engine/en.json'),'utf8')),said=new Set(),bare=[],holes=k=>[...new Set([...k.matchAll(/\{(\d+)/g)].map(m=>m[1]))].sort().join()
for(const f of FILES){const s=fs.readFileSync(file(f),'utf8'),a=s.indexOf(TOLD);for(const e of strings(s))if(e.said)said.add(e.key);else if(han.test(e.key)&&!STAYS.some(r=>r.test(e.key))&&!(a>=0&&e.at>a))bare.push(`${f}:${s.slice(0,e.at).split('\n').length}  ${e.key.slice(0,60)}`)}
const none=[...said].filter(k=>!(k in EN)),old=Object.keys(EN).filter(k=>!said.has(k)),odd=[...said].filter(k=>k in EN&&holes(k)!==holes(EN[k])),ends=Object.entries(EN).filter(([k,v])=>!v||/[\r\t]/.test(v)||/ $/.test(v)&&!/[，。；：」的]$|存档$/.test(k)).map(([k])=>k),left=Object.entries(EN).filter(([,v])=>/[\u4e00-\u9fff]/.test(v.replace('语言',''))).map(([k])=>k)
for(const[title,L]of[['no English yet',none],['no longer said',old],['other numbers in the English',odd],['Chinese in the English',left],['empty, or a stray sign at the end',ends],['not said through zh',bare]])if(L.length)console.log(`${title}: ${L.length}\n${L.map(k=>'  '+k).join('\n')}`)
console.log(`${said.size} said, ${said.size-none.length} in English`);process.exitCode=none.length||old.length||odd.length||left.length||ends.length||bare.length?1:0
