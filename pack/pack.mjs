// The package for players: release/charworld_<version>_win.zip, to be unpacked and opened with CharWorld.exe where neither Node, .NET, Visual Studio nor Python is.
//   node pack/pack.mjs
// Everything is built anew in release/build from the files git knows (as they are now, committed or not), so nothing of this working copy's own gets in: no worlds, settings, logs or keys.
// It needs what the README asks for to build the game, the Windows Terminal in term/, and the .NET 8 runtime; Node and .NET are taken from this computer.
import fs from 'fs';import os from 'os';import path from 'path';import {spawn,execFileSync} from 'child_process';import {fileURLToPath} from 'url'
const VERSION='0.1'
const ROOT=path.join(path.dirname(fileURLToPath(import.meta.url)),'..'),OUT=path.join(ROOT,'release'),B=path.join(OUT,'build'),NAME=`charworld_${VERSION.replace(/\./g,'_')}_win`,D=path.join(OUT,NAME),ZIP=D+'.zip'
const stop=m=>{console.error(m);process.exit(1)},git=(...a)=>execFileSync('git',a,{cwd:ROOT,encoding:'utf8'}),copy=(from,to,filter)=>fs.cpSync(from,to,{recursive:true,filter})
const run=(what,cmd,args,o={})=>new Promise((ok,no)=>{const t=performance.now(),p=spawn(cmd,args,{cwd:B,windowsHide:true,stdio:['ignore','pipe','pipe'],...o});let said='';for(const s of[p.stdout,p.stderr])s.on('data',d=>said+=d);p.on('error',no);p.on('close',c=>{if(c)return no(new Error(`${what} failed (${c})\n${said}`));console.log(`${what}  ${((performance.now()-t)/1000).toFixed(0)} s`);ok()})})
const cmd=(file,env)=>run(file,'cmd.exe',['/d','/c',file.replace(/\//g,'\\')],{env:{...process.env,...env}})

// ---- what is taken from this computer
if(process.versions.node.split('.')[0]!=='24')stop(`Node 24 is wanted, this is ${process.version}`)
if(!fs.existsSync(path.join(ROOT,'term','WindowsTerminal.exe')))stop('term/ has no Windows Terminal: see the README')
const NET=path.dirname(execFileSync('where.exe',['dotnet'],{encoding:'utf8'}).split(/\r?\n/)[0]),newest=(dir,like)=>fs.readdirSync(dir).filter(n=>like.test(n)).sort((a,b)=>a.localeCompare(b,'en',{numeric:true})).pop()
const FX=path.join('shared','Microsoft.NETCore.App'),fx=newest(path.join(NET,FX),/^8\.0\.\d+$/),HOST=path.join('host','fxr'),host=newest(path.join(NET,HOST),/^\d+\.\d+\.\d+$/);if(!fx)stop('the .NET 8 runtime is not installed')

// ---- built, from a copy of what git knows
for(const f of[B,D,ZIP])fs.rmSync(f,{recursive:true,force:true});for(const f of git('ls-files','-z','--cached','--others','--exclude-standard').split('\0'))if(f&&!/^(docs|life\/tests)\//.test(f)&&fs.existsSync(path.join(ROOT,f)))copy(path.join(ROOT,f),path.join(B,f))
const net={DebugType:'none'} // (what they run on is runtime/dotnet: main.mjs tells them)
const native=async()=>{for(const f of['gpu/build.cmd','gpu/text.cmd','gpu/keys.cmd'])await cmd(f);await run('CharWorld.exe','cmd.exe',['/d','/s','/c','"call "C:\\Program Files\\Microsoft Visual Studio\\2022\\Community\\VC\\Auxiliary\\Build\\vcvars64.bat" >nul && rc /nologo start.rc && cl /nologo /O2 /EHsc /std:c++17 /utf-8 start.cpp start.res /Fe:CharWorld.exe /link user32.lib shell32.lib /subsystem:windows"'],{cwd:path.join(B,'pack'),windowsVerbatimArguments:true})}
const managed=async()=>{for(const f of['agent/build.cmd','life/host/build.cmd'])await cmd(f,net)}
try{await Promise.all([native(),managed()])}catch(e){stop(e.message)}

// ---- laid out
const put=(from,to=from,filter)=>copy(path.join(B,from),path.join(D,to),filter)
for(const f of fs.readdirSync(B))if(f.endsWith('.mjs')&&f!=='words.mjs')put(f)
for(const f of['key.cmd','key.ps1','agent/prompt.md','agent/prices.json','agent/run','guide','life/content','gpu/eye.node','gpu/text.node','gpu/keys.node'])put(f)
put('engine','engine',f=>!f.endsWith('.py'));put('life/run','life/run',f=>!/[\\/]runtimes[\\/](?!win-x64)/.test(f));put('pack/CharWorld.exe','CharWorld.exe');put('pack/licenses','licenses')
// (the terminal as it came, with the settings git knows and not what it noted down for itself since)
copy(path.join(ROOT,'term'),path.join(D,'term'),f=>path.relative(path.join(ROOT,'term'),f).split(path.sep)[0]!=='settings');put('term/settings')
const R=path.join(D,'runtime');copy(process.execPath,path.join(R,'node.exe'));for(const f of['LICENSE.txt','ThirdPartyNotices.txt',path.join(FX,fx),path.join(HOST,host)])copy(path.join(NET,f),path.join(R,'dotnet',f))
fs.writeFileSync(path.join(D,'readme.txt'),'\ufeff'+fs.readFileSync(path.join(ROOT,'pack','readme.txt'),'utf8').replace('{version}',VERSION).replace(/\r?\n/g,'\r\n'))

// ---- nothing private in it: no key, no name of a folder of whoever packs it
const home=os.homedir(),bad=[home,home.replace(/\\/g,'/'),home.replace(/\\/g,'\\\\'),ROOT,ROOT.replace(/\\/g,'\\\\')].flatMap(s=>[Buffer.from(s),Buffer.from(s,'utf16le')]);let files=0,bytes=0
for(const e of fs.readdirSync(D,{recursive:true,withFileTypes:true}))if(e.isFile()){const f=path.join(e.parentPath,e.name),b=fs.readFileSync(f);files++;bytes+=b.length;if(bad.some(s=>b.includes(s))||/\bsk-(proj-|ant-)?[A-Za-z0-9_-]{24,}/.test(b.toString('latin1')))stop(`${f} has a key or a folder of this computer in it: not packed`)}
for(const f of['worlds','settings.json','log.txt','shown','term/settings/state.json'])if(fs.existsSync(path.join(D,f)))stop(`${f} does not belong in it: not packed`)

// ---- and packed, with its files at the top as they are to lie in the folder
try{await run('zip',path.join(process.env.SystemRoot,'System32','tar.exe'),['-a','-cf',ZIP,'-C',D,...fs.readdirSync(D)])}catch(e){stop(e.message)}
fs.rmSync(B,{recursive:true,force:true})
console.log(`${ZIP}\n${files} files, ${(bytes/1048576).toFixed(0)} MB, zipped ${(fs.statSync(ZIP).size/1048576).toFixed(0)} MB; Node ${process.versions.node}, .NET ${fx}`)
