// The towns of one world. Each part of it - the place it began with (''), and every region that has grown beside it (regions/<id>) - has residents of its own: a process of
// life/run/life.exe in its own folder. Here is decided which of them run, which one the player belongs to, whose clock is the world's, and how what the player owns goes from one
// to the next without ever being in two places or in none (travel.json). Neither terminal nor picture is needed: main.mjs says where the player is and hears what the towns tell.
// A world that has not grown has one town, begun and told exactly what it was before there were regions.
import fs from 'fs';import os from 'os';import net from 'net';import path from 'path';import {spawn} from 'child_process';import {createHash} from 'crypto'
const NEAR=80,RUN=5,DEEP=3,LEVEL=10,FAR=7200,DAYS=3*86400,FAST=60,TRIES=3,WAIT=15000,SAVES=600,ANSWER=60,STILL=.4,read=f=>{try{return JSON.parse(fs.readFileSync(f,'utf8'))}catch{return null}},r2=v=>+v.toFixed(2)
// a file is there whole or as it was; what is locked by somebody who reads it is tried again
const nap=ms=>Atomics.wait(new Int32Array(new SharedArrayBuffer(4)),0,0,ms),puts=new Map();export function whole(f,t,sure){puts.set(f,(puts.get(f)||0)+1);const n=`${f}.${process.pid}.new`;for(let i=0;;i++)try{const h=fs.openSync(n,'w');try{fs.writeFileSync(h,t);if(sure)fs.fsyncSync(h)}finally{fs.closeSync(h)}fs.renameSync(n,f);return true}catch(e){if(i>=(sure?8:1)||!['EPERM','EACCES','EBUSY'].includes(e.code)){try{fs.rmSync(n,{force:true})}catch{}return false}nap(25)}}
// What is written again every few seconds: beside the picture, which does not wait for the disk, and down on it before it takes the old one's place - when a computer fails, a file that was only just renamed is
// there in its full length with nothing but zeros in it. (One that was overtaken by a later one is dropped.) It answers with why it could not be, or nothing
export async function soon(f,t){const k=(puts.get(f)||0)+1,n=`${f}.${process.pid}.${k}.new`;puts.set(f,k);try{const h=await fs.promises.open(n,'w');try{await h.writeFile(t);await h.sync()}finally{await h.close()}for(let i=0;puts.get(f)===k;i++)try{fs.renameSync(n,f);return}catch(e){if(i>4)throw e;await new Promise(q=>setTimeout(q,50))}}catch(e){await fs.promises.rm(n,{force:true}).catch(()=>{});return e.message}await fs.promises.rm(n,{force:true}).catch(()=>{})}
// how far inside a part a point lies (less than nothing: outside), and how far it is from it
export const deep=(p,x,z)=>Math.min(p.size[0]/2-Math.abs(x-p.at[0]),p.size[1]/2-Math.abs(z-p.at[1])),far=(p,x,z)=>Math.hypot(Math.max(0,Math.abs(x-p.at[0])-p.size[0]/2),Math.max(0,Math.abs(z-p.at[1])-p.size[1]/2)),partAt=(parts,x,z)=>parts.reduce((a,b)=>far(b,x,z)<far(a,x,z)?b:a)
// Whose the player is now. v: {at: [x, z] or null, ride, hold, touch, still: for how many seconds they have stood, was: the part they were well inside of at the last look}.
// On something that carries them they stay whose they were when they got on (what goes over the border itself says when: cross); standing by a thing or a person of another town they are that town's (or it would not answer);
// else that of the ground they walk on, but not while something of the one they come from is within reach
export function whose(v,parts,here,up){if(!v.at||v.ride||v.hold)return here;const t=v.touch||{};if(t.other!==undefined&&t.other!==here&&v.still>=STILL&&up(t.other))return t.other
  if(t.by||t.ride||t.beast||t.game||t.line||t.good)return here;const p=parts.find(p=>deep(p,...v.at)>=DEEP);return p&&p.id!==here&&p.id===v.was?p.id:here}
// which towns are to run, the most needed first. v: {in, at, speed: metres a second, asked: a Set, left: Map of where a vehicle of a town was left}; on: a Set of those that do (they are given up later than they are taken, also by somebody who ran there and stands still now: else a town would begin and end with every halt)
export function wanted(v,parts,on,max=1e9){const L=[];for(const p of parts){const g=on.has(p.id)?1.5:1,c=v.left?.get(p.id);let k=p.id===v.in?-2:v.asked?.has(p.id)?-1:null;if(k===null&&v.at){const d=far(p,...v.at),e=c?Math.hypot(c[0]-v.at[0],c[1]-v.at[1]):1e9;if(d<(NEAR+15*Math.max(v.speed||0,on.has(p.id)?RUN:0))*g)k=d;if(e<NEAR*g)k=Math.min(k??1e9,e)}if(k!==null)L.push([k,p.id])}return L.sort((a,b)=>a[0]-b[0]).slice(0,max).map(q=>q[1])}
const TELL=/^\{"(clock|came|open|none|problem|parcel|arrived|lived|hero|aboard|kept)"/
// who comes from a place where nobody lives has what one has on the first day in any town
const FIRST=()=>({money:30,stock:{},goods:{},own:{},knows:{},body:{}})
export class Towns{
  // world: its name; folder; life: the program; env(): what its processes are to have; built(folder): the file a town stands on; on(what, …) as below; spawn, clock (seconds), mem (bytes) for whoever tries this without them
  //   'lines' (town, lines)   what it told      'here' (part, was)   the player belongs to another one now      'end' (town, code)      'wait' (part)   it has to wake up before the player can be its      'kept' (what came of it)   see saves
  constructor(o){Object.assign(this,{spawn,clock:()=>performance.now()/1000,mem:os.totalmem(),note(){},on(){},parts:[{id:'',at:[0,0],size:[0,0]}],busy:new Set(),asked:new Set(),minds:false,T:new Map(),fell:new Map(),prints:new Map(),left:new Map(),tried:new Map(),lead:null,time:null,trip:null,top:0,later:0,saved:0,kept:null,saving:null,tries:0,closing:false,v:{},at:null,speed:0,since:0,was:null,lock:null,taken:false,due:null,travel:{n:0,in:'',parcel:null}},o);this.fetch();this.max=Math.max(2,Math.floor(this.mem/2**32))}
  // (false: it is there, but somebody has it open and it cannot be read: whoever began without it would write over where the purse is)
  // It may also be gone, broken off, or an older one put back. The town that it names knows of every crossing it had part in, unless that was ended before it could keep it, and so do those that were kept after it was written
  // (they are few: the towns that ran last; where there is none, it has been written since by somebody else). Only when one of these had part in a later one, or nothing is named, all of them are asked
  fetch(){const f=path.join(this.folder,'travel.json');let t=null,w=0;try{t=fs.readFileSync(f,'utf8');w=fs.statSync(f).mtimeMs}catch(e){if(e.code!=='ENOENT')return false}if(t!==null)try{t=JSON.parse(t.replace(/^\ufeff/,''))}catch{t={}}
    const ok=t&&Number.isInteger(t.n)&&typeof t.in==='string',late=ok&&this.ids.filter(id=>this.wrote(id)>w),q=ok&&!(late.length?[t.in,...late]:this.ids).some(id=>(this.last(id).crossed||0)>t.n)?{n:0}:this.found(t?.parcel);if(!q)return false;this.travel=ok&&q.n<=t.n?t:{at:t?.at,now:t?.now,hero:t?.hero,...q};if(this.travel!==t&&(q.n||fs.existsSync(f)))this.note(`${this.world}: travel.json ${ok?'is older than the towns':t?'cannot be used':'is gone'}: the player's things are in ${q.in||'the first place'}, after ${q.n} crossings`);if(this.travel.now>0&&this.lead===null)this.time={now:this.travel.now,speed:0,at:this.clock()};return true}
  // One window at a time has the towns of a world that has grown: two, each with a purse and a travel.json of its own, would lose what the player owns or have it twice. A name that the
  // system gives to one alone, and takes back when that one ends in whatever way; what the other left is read then. (Where it cannot be had at all nobody is kept waiting)
  holds(){if(this.lock)return this.lock.ok;const s=net.createServer(),l=this.lock={s,ok:false},mine=()=>{const{hero}=this.travel;if(this.closing||!this.fetch())return s.close(()=>this.lock=null);l.ok=true;this.taken=false;this.travel.hero??=hero;for(const t of this.T.values())this.settle(t);this.look()}
    s.unref();s.on('error',e=>{if(l.ok)return;if(e.code!=='EADDRINUSE')return mine();this.taken=true;this.lock=null});s.listen(`\\\\.\\pipe\\charworld-${createHash('sha256').update(path.resolve(this.folder).toLowerCase()).digest('hex')}`,mine);return false}
  // every town has kept with its state which crossing it had part in last, and whether the player went away by it (LifeCrossing.cs; only these few lines are read of it): where they did not, there the purse lies.
  // Whatever travel.json says: it may be gone, broken off, or an older one put back. (A save may be too: then the town opens as it was on the last morning that can be read, Session.cs Load, and so it is asked here)
  get ids(){let N=[];try{N=fs.readdirSync(path.join(this.folder,'regions'))}catch{}return N.length?['',...N]:[]}
  save(id){return path.join(this.dir(id),'life','state','now.json')}
  wrote(id){try{return fs.statSync(this.save(id)).mtimeMs}catch{return 0}}
  last(id,sure){const f=this.save(id),d=path.dirname(f),got=q=>{try{return q()}catch(e){if(sure&&['EPERM','EACCES','EBUSY'].includes(e.code))throw e;return null}},one=f=>got(()=>{const b=fs.readFileSync(f),i=b.indexOf('"_last"');return b.toString('latin1',b.length-9).trimEnd().endsWith('}')?i<0?{}:JSON.parse(`{${b.toString('utf8',i,b.indexOf('}',i)+1)}}`)._last:null})
    let l=one(f);if(!l)for(const n of(got(()=>fs.readdirSync(d))||[]).filter(n=>/^auto-/.test(n)).sort().reverse())if(l=one(path.join(d,n,'now.json')))break;return l||{}}
  // (null: one of them cannot be read just now, and it may be the one. p, the last parcel that is known: where nobody has the purse, the town it was brought to having ended before it was kept, it comes once more from that; where none is known either, they have what one has on the first day)
  found(p=null){let L;try{L=this.ids.map(id=>{const l=this.last(id,true);return{id,n:l.crossed||0,here:!('nowhere'in l)||l.nowhere>(l.crossed||0)}}).filter(q=>q.n>0).sort((a,b)=>b.here-a.here||b.n-a.n)}catch{return null}const n=Math.max(0,...L.map(q=>q.n));return!n?{n:0,in:'',parcel:null}:L[0].here?{n,in:L[0].id,parcel:null,took:true}:{n:n+1,in:'',parcel:p||FIRST()}}
  get in(){return this.travel.in}
  get here(){const t=this.T.get(this.in);return t&&!t.over&&!t.only?t:null}
  // (once a purse has gone from one town to another it is looked after, even while the region it lies in is not to be seen)
  get many(){return this.parts.length>1||this.travel.n>0}
  dir(id){return id?path.join(this.folder,'regions',id):this.folder}
  lives(id){return fs.existsSync(path.join(this.dir(id),'life','life.lua'))}
  can(id){return!this.busy.has(id)&&this.lives(id)&&fs.existsSync(this.life)&&!this.fallen(id)}
  up(id){const t=this.T.get(id);return!!t&&t.open&&!t.gone&&!t.over}
  runs(id){const t=this.T.get(id);return!!t&&!t.gone&&!t.over&&!t.only}
  level(id){const t=this.T.get(id);return this.up(id)&&(this.lead===id||this.now()-t.came<LEVEL)}
  // the world's hour: the clock of the town that leads (it is told at least every other second; a train with the player in it stops that clock at the border, and nobody is to be past it by then)
  now(){const t=this.time;return t?Math.min(t.now+t.speed*Math.min(3,this.clock()-t.at),Math.max(t.now,this.lead===this.in&&this.here?.aboard?.till||1e18)):0}
  stands(){if(this.time)this.time={now:this.now(),speed:0,at:this.clock()}}
  // (up without being open: it has said that it cannot begin, and waits for its life.lua to be another)
  state(id){const t=this.T.get(id);return t&&!t.over&&!t.only?!t.open?t.up?'failed':'opening':this.many&&!this.level(id)?'behind':'up':this.fallen(id)?'failed':this.can(id)?'opening':'none'}
  // ---- what a town stands on: only when that has become another one is it begun again (a file that was written once more with the same bytes is the same)
  print(id){const f=this.built(this.dir(id));let key=f+' 0';try{const s=fs.statSync(f);key=`${f} ${s.mtimeMs} ${s.size}`}catch{}const was=this.prints.get(id);if(was?.key===key)return was;let h='';try{h=createHash('sha256').update(fs.readFileSync(f)).digest('hex')}catch{if(was&&!key.endsWith(' 0'))return was}const p={key,h};this.prints.set(id,p);return p}
  // one that ended with an error is left alone until its world is another; with several towns the player's purse lies in one, so it is tried three times more
  mark(id){let l=0;if(this.many)try{l=fs.statSync(path.join(this.dir(id),'life','life.lua')).mtimeMs}catch{}return`${this.print(id).key} ${l}`}
  fallen(id){const f=this.fell.get(id);return!!f&&(f.n>TRIES||!this.many)&&f.key===this.mark(id)}
  // ---- one of them begins, speaks, ends
  say(t,o){if(t&&!t.gone&&!t.over&&!t.only)t.p.stdin.write(JSON.stringify(o)+'\n')}
  // (top: no crossing may have a number that a town has had already, from another window say: it would take it for an old one, and the player could never leave again)
  begin(id){const q=this.parts.find(p=>p.id===id),many=this.many,a=[this.dir(id)];if(many){this.top=Math.max(this.top,this.last(id).crossed||0);if(id)a.push('--realm',`${id},${q.at[0]},${q.at[1]}`);if(this.time)a.push('--now',String(r2(this.now())))}
    const t=this.run(id,a,{key:this.mark(id),built:this.print(id).h,open:false,up:false,came:-1e18,book:false,read:false,follows:false});if(many){if(this.lead===null||!this.runs(this.lead)){const o=[...this.T.keys()].find(k=>this.up(k));if(o===undefined)this.lead=id;else this.hand(o)}if(this.lead!==id)this.follow(t);this.beside(t);this.settle(t)}if(this.minds&&id===this.in)this.say(t,{minds:true})}
  run(id,args,more){const p=this.spawn(this.life,args,{stdio:['pipe','pipe','pipe'],windowsHide:true,env:this.env()}),t={part:id,world:this.world,p,gone:false,over:false,only:false,...more};this.T.set(id,t);let buf='',err=''
    p.stdout.setEncoding('utf8');p.stdout.on('data',b=>{buf+=b;const L=buf.split('\n');buf=L.pop();const M=L.filter(l=>l.trim());if(M.length)this.hear(t,M)});p.stderr.setEncoding('utf8');p.stderr.on('data',b=>err=(err+b).slice(-3000));p.stdin.on('error',()=>{})
    // (closed, not only ended: its last line may be what the player owns)
    p.on('error',e=>{this.note(e.message);this.ended(t,1)});p.on('close',c=>{if(err)this.note(`${this.world}${id&&'/regions/'+id} life: ${err}`);this.ended(t,c)});return t}
  // (one of several that is still being opened reads nothing until it is, and has lived nothing yet that it could lose: nobody waits for it)
  quit(t){if(t.pass&&!t.over)t.p.kill();if(t.gone||t.over||t.only)return;t.gone=true;if(this.many&&!t.up)t.p.kill();else t.p.stdin.end('{"quit":1}\n')}
  ended(t,c){if(t.over)return;t.over=true;this.answered(t,c===0?'':`life.exe ended with ${c}`);if(!t.only&&c){if(!this.many)this.fell.set(t.part,{key:t.key,n:1});else if(!t.gone){const f=this.fell.get(t.part),long=t.since&&this.clock()-t.since>60;this.fell.set(t.part,{key:t.key,n:!f||long||f.key!==t.key?1:f.n+1})}}
    if(this.lead===t.part&&!t.only){this.stands();this.lead=null}const q=this.trip;if(q&&q.from===t.part&&!q.parcel){if(t.only)this.parcel(q.n,null,`life.exe --parcel ended with ${c}`);else this.trip=null}this.on('end',t,c);t.done?.()}
  // ---- what they tell: a few lines are looked at here, and all but those that are only between them and this go on to whoever listens
  hear(t,L){const M=[];for(const l of L){const k=TELL.exec(l)?.[1];if(!k){M.push(l);continue}let o;try{o=JSON.parse(l)}catch{M.push(l);continue}
      if(k==='came')t.came=o.came;else if(k==='parcel')this.parcel(o.parcel?.n??o.n,o.parcel,o.why);else if(k==='arrived')this.arrived(t,o.arrived);else if(k==='lived')this.travel.kept={...this.travel.kept,[t.part]:o.lived};else if(k==='kept'){if(this.saving?.n===o.kept?.id)this.answered(t,o.kept.not)}else M.push(l)
      if(k==='open'){t.open=t.up=true;t.since??=this.clock();t.came=Math.max(t.came,o.open.now);if(this.lead===t.part&&!t.follows)this.time={now:Math.max(o.open.now,this.now()),speed:this.time?.speed||0,at:this.clock()}}else if(k==='none'||k==='problem')t.up=true
      else if(k==='aboard')t.aboard=o.aboard;else if(k==='hero'){if(!t.part)this.travel.hero=o.hero}else if(k==='clock'&&this.lead===t.part){const[now,speed]=o.clock,was=this.time;this.time={now,speed,at:this.clock()};t.came=now;t.follows=false;if(this.many&&Math.abs((was?.speed??-1)-speed)>.01)this.followers()}}
    if(M.length)this.on('lines',t,M)}
  // (while they are on their way it waits: told after all if they stay, and to nobody if they go, for it was of the town they were in)
  tell(o){const q=this.trip;if(q)q.said.push(o);else this.say(this.here,o)}
  stays(q){this.trip=null;for(const o of q.said)this.tell(o)}
  // to all of them, the player's first
  all(o){const h=this.here;this.say(h,o);for(const t of this.T.values())if(t!==h)this.say(t,o)}
  // ---- who leads: the player's town, when it is there and not behind; while it is not (a builder is at it), another that runs
  follow(t){t.follows=true;this.say(t,{follow:[r2(this.now()),this.time?.speed||0]})}
  followers(){for(const t of this.T.values())if(t.part!==this.lead&&t.open)this.follow(t)}
  // (nor one that has said it cannot begin, its life.lua being broken: the hour would stand still everywhere until somebody mends it)
  leads(){let l=this.lead;const q=this.T.get(l);if(l!==null&&(!this.runs(l)||q.up&&!q.open))l=null;if(l===null)l=[this.in,...this.T.keys()].find(id=>this.up(id))??(this.runs(this.in)?this.in:null);else if(l!==this.in&&this.level(this.in))l=this.in;if(l!==this.lead)this.hand(l)}
  hand(l){const was=this.T.get(this.lead);if(this.runs(this.lead)&&this.lead!==l)this.follow(was);this.lead=l;const t=this.T.get(l);if(t&&t.follows){this.follow(t);this.say(t,{follow:null})}}
  // where the other parts lie: who comes "from outside" does not come through a neighbour's houses
  beside(t){const L=this.parts.filter(p=>p.id!==t.part);if(L.length)this.say(t,{beside:L.map(({at:[x,z],size:[w,d]})=>[x-w/2,z-d/2,x+w/2,z+d/2])})}
  // ---- the player goes from one to another. Every crossing has a number, one more each time. The town that is left gives a parcel of all they own, but goes on having it until the parcel is
  // written into travel.json: from there on that is the truth, the old town drops its copy ('left') and the new one takes the parcel ('arrive'), each once for a number. Whatever ended in the
  // middle is told the same again when it is next opened, so nothing is lost and nothing is there twice. "to" stands in the file while a parcel is asked for: whoever finds it so begins anew
  settle(t){const{n,parcel}=this.travel;if(n>0)this.say(t,t.part===this.in?{arrive:{...parcel,n}}:{left:n})}
  arrived(t,n){if(t.part===this.in&&n===this.travel.n&&!this.travel.took)this.keep({took:true})}
  keep(p={},sure){const t={...this.travel,...p,kept:{...this.travel.kept}};for(const q of this.T.values())if(q.open&&!q.over)t.kept[q.part]=r2(q.came);if(this.time)t.now=r2(this.now());if(this.at4)t.at=this.at4;this.saved=this.clock();const f=path.join(this.folder,'travel.json'),no=e=>e&&this.note(`${this.world}: travel.json was not written${e===true?'':': '+e}`);if(sure&&!whole(f,JSON.stringify(t),true)){no(true);return false}if(!sure)this.due=soon(f,JSON.stringify(t)).then(no);this.travel=t;return true}
  // A train goes over the border with them (aboard.over: it stands there, and the clock with it, till the next town has them; LifeRails.cs), whatever else they do and however fast the hours went. Where nobody is to be had for them it lets them off
  cross(){const q=this.trip;if(q){if(q.parcel)this.over();return}const now=this.clock();if(now<this.later)return;const h=this.T.get(this.in),there=h&&!h.over;if(there&&(h.gone||h.only||!h.open||this.travel.n>0&&!this.travel.took))return
    const by=there&&h.aboard?.over?h.aboard.next:undefined,fast=(this.time?.speed||0)>FAST,to=by??(fast?this.in:whose(this.v,this.parts,this.in,id=>this.up(id)));if(to===this.in){if(this.travel.to!==undefined&&there)this.go(this.in);return}
    if(!this.level(to)){if(by!==undefined&&(!this.parts.some(p=>p.id===by)||/failed|none/.test(this.state(by))))this.say(h,{off:1});else if(this.runs(to)||this.can(to))this.on('wait',to);return}this.go(to)}
  go(to){const n=Math.max(this.travel.n,this.top)+1,from=this.in,q=this.trip={n,from,to,parcel:null,said:[]};if(!this.keep({to},true)){this.later=this.clock()+5;this.stays(q);return}
    if(this.up(from))this.say(this.T.get(from),{leave:n});else if(!this.lives(from))this.parcel(n,this.travel.parcel||FIRST());else if(this.travel.n>0&&!this.travel.took)this.parcel(n,this.travel.parcel);else this.run(from,[this.dir(from),'--parcel',String(n)],{only:true});return q}
  // (a town that had to go back to an older state may tell in "crossed" that it never took the last parcel: then that one still counts)
  parcel(n,p,why){const q=this.trip;if(!q||q.n!==n||q.parcel)return;if(!p){this.note(`${this.world}: the player stays: ${why||'no parcel'}`);this.later=this.clock()+5;this.keep({to:undefined});this.stays(q);return}
    const{line}=p;if(p.crossed<this.travel.n&&this.travel.parcel)p=this.travel.parcel;const{crossed,...o}=p;o.line=line;q.parcel={...o,n,knows:{...this.travel.parcel?.knows,...o.knows}};this.over()}
  over(){const q=this.trip,A=this.T.get(q.from);let to=q.to;if(to!==q.from&&!this.up(to)&&!this.closing&&this.up(q.from))to=q.from;
    // (what they sit in is another line in every town: that of the one they come to)
    const l=q.parcel.line,parcel={...q.parcel,line:l&&(to===l.land?{line:l.line,naps:l.naps,paid:l.paid}:to===q.from?{line:l.here,naps:l.naps,paid:l.paid,back:true}:undefined)};if(!this.keep({n:q.n,in:to,parcel,took:false,to:undefined},true))return;this.trip=null;if(A)A.aboard=null;const B=this.T.get(to)
    if(to!==q.from&&this.runs(q.from)){this.say(A,{left:q.n});this.say(A,{me:null});this.say(A,{minds:false});this.follow(A)}
    if(this.runs(to)){this.say(B,{arrive:{...parcel,n:q.n}});if(to!==q.from){this.follow(B);this.say(B,{follow:null});this.lead=to;this.say(B,{minds:!!this.minds})}if(this.v.me)this.say(B,{me:this.v.me})}if(to===q.from)this.stays(q);this.on('here',to,q.from)}
  // ---- all that are awake keep what they have lived, as each of them does every morning and when it ends: every SAVES seconds, for a computer may fail in the middle of a day, and when whoever plays says so
  // (asked). What came of it is told when the last of them has answered: 'kept' ({asked, all: how many there were, bad: [[part, why], …]}). One that ends meanwhile has kept itself by that
  saves(asked){const L=[...this.T.values()].filter(t=>t.open&&!t.gone&&!t.over&&!t.only),q=this.saving={n:++this.tries,asked:!!asked||!!this.saving?.asked,since:this.clock(),wait:new Set(L),all:L.length,bad:[]};this.kept=q.since;for(const t of L)this.say(t,{keep:{id:q.n,timed:!asked}});if(this.lock?.ok&&!this.keep({},true))q.bad.push([null,'travel.json']);this.answered()}
  answered(t,not){const q=this.saving;if(!q||t&&!q.wait.delete(t))return;if(not)q.bad.push([t.part,not]);if(q.wait.size)return;this.saving=null;this.on('kept',q)}
  // ---- every 400 ms
  set(o){const was=JSON.stringify(this.parts);Object.assign(this,o);if(JSON.stringify(this.parts)!==was)for(const t of this.T.values())this.beside(t)}
  // v: {me: as the towns are told it, or null while nobody walks; at4: [x, z, y, yaw]; touch; ride: the id of what carries them, or null; hold: not to be moved about (sitting, throwing, in the middle of a talk)}
  see(v){const now=this.clock(),a=v.me?[v.me[0],v.me[2]]:null,dt=now-this.since;if(a&&this.at){const d=Math.hypot(a[0]-this.at[0],a[1]-this.at[1]),s=dt>0?d/dt:0;this.speed=s>150?0:Math.max(s,this.speed*.85);if(d>.05)this.stood=now}else this.stood=now;this.since=now
    if(v.ride){this.on_=v.ride;}else if(this.on_&&a){const p=/^([^/]+)\/./.exec(this.on_)?.[1]||'';this.left.set(p,a);this.on_=null}if(a){this.at=a;if(v.at4)this.at4=v.at4}
    const p=a&&this.parts.find(p=>deep(p,...a)>=DEEP);this.v={...v,at:a,still:now-this.stood,was:this.was};this.was=p?p.id:null;this.look()}
  look(){if(this.closing)return;const many=this.many;if(many&&!this.holds())return;if(this.saving&&this.clock()-this.saving.since>ANSWER)for(const t of[...this.saving.wait])this.answered(t,'no answer');if(this.clock()-(this.kept??=this.clock())>SAVES&&!this.trip)this.saves();const next=this.here?.aboard?.next,asked=next===undefined?this.asked:new Set([...this.asked,next]);/* where a train takes them somebody is to be up when they come */const on=new Set([...this.T.values()].filter(t=>!t.over&&!t.only).map(t=>t.part)),W=wanted({in:this.in,at:this.at,speed:this.speed,asked,left:this.left},this.parts,on).filter(id=>this.can(id)).slice(0,this.max),fast=(this.time?.speed||0)>FAST
    // One that has fallen hours behind (the player sleeps, or years went by) would work through every minute of them: it is closed, and opened again when the clock goes as usual; then it goes over the time it missed at large.
    // (one that is still behind after that has a reason, a fire that has to burn out: it is left to it)
    for(const t of this.T.values()){if(t.over||t.gone||t.only)continue;const late=many&&t.open&&t.part!==this.lead&&this.now()-t.came>FAR;if(!late&&t.open)t.level=true;if(!W.includes(t.part)||t.built!==this.print(t.part).h||late&&t.level&&!asked.has(t.part))this.quit(t)}
    for(const id of W){const t=this.T.get(id);if(t&&!t.over)continue;if(many&&id!==this.in&&(fast&&!asked.has(id)||!this.time&&W.includes(this.in)))continue;this.begin(id)}
    if(many){this.leads();this.followers();this.cross();this.bring(W);if(this.clock()-this.saved>10)this.keep()}
    // (the land the train goes on to is not in this world's list any more)
    else if(this.here?.aboard?.over)this.say(this.here,{off:1})}
  // Where nobody is near nobody lives; but a town left alone for weeks would have all of them to go over when somebody comes after all, half a minute a month for a large one, and they stand and wait for it.
  // So one that lies days behind is brought to the present hour by itself (--pass), one after the other, behind all else that runs here, and ends again. No model is asked for it. Who comes near meanwhile does
  // not wait for that: it is ended, and has done nothing then. (kept, in travel.json: up to when each has lived, as far as it was seen here)
  bring(W){const L=[...this.T.values()].filter(t=>!t.over),near=id=>W.includes(id)||!this.can(id);for(const t of L)if(t.pass&&near(t.part))t.p.kill();if(!this.time||this.trip||this.time.speed>FAST||L.length>=this.max||L.some(t=>t.only||t.gone||!t.up))return
    const now=this.now(),K=this.travel.kept||{},q=this.parts.find(({id})=>now-Math.max(K[id]||0,this.tried.get(id)||0)>DAYS&&!near(id)&&!L.some(t=>t.part===id));if(!q)return;this.tried.set(q.id,now)
    const t=this.run(q.id,[this.dir(q.id),...(q.id?['--realm',`${q.id},${q.at[0]},${q.at[1]}`]:[]),'--pass',String(r2(now))],{only:true,pass:true});try{os.setPriority(t.p.pid,10)}catch{}}
  // all of them keep themselves and end; when it is over nothing of the world is held any more. leaving: the program ends, and does not wait for ever; while it only goes to another place each is given the
  // time it needs (a large one, or one that is still being opened), for one that is ended before it has kept itself loses what was lived since. (due: travel.json that is still on its way to the disk. The name
  // is given back when it is there: a slow one would come over what the next window has written meanwhile)
  close(leaving){if(!this.closing){this.closing=true;if(this.lock?.ok)this.keep({},true)}const L=[...this.T.values()].filter(t=>!t.over);for(const t of L)this.quit(t);return Promise.all(L.map(t=>new Promise(ok=>{if(t.over)return ok();const late=leaving&&setTimeout(()=>{t.p.kill();ok()},WAIT);t.done=()=>{clearTimeout(late);ok()}}))).then(()=>this.due).then(()=>this.lock?.s.close())}}
