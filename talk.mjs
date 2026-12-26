// The talk with the builder, set as Claude Code sets it in a terminal: one size of letter on a grid of columns, a blank line between one thing and the next;
// ❯ what one said, ● what it says and does, ⎿ what came of it, ✻ how long it took, dim what it thinks; under it a line to write on between two rules.
// A / opens the commands over that line, two columns wide; a command with something to choose puts its list in the line's place.
// Here is only decided what stands where: lines of {l: [[column, text, colour, bold]], bg, rule, hit: [[from, to, what a click does]], cur}. Drawn by panel.mjs
// (real letters), by face.mjs (letters of dots, where the terminal shows no pictures) or by screen.mjs' band (a small window).
import {len,cut,wrap} from './screen.mjs';import {zh} from './engine/tongue.mjs'
export const T={ink:0xf0ece0,text:0xd6d9d2,mid:0xa9b0ab,dim:0x838b87,faint:0x4d5653,accent:0xe0a35c,teal:0x74c4b2,red:0xf08a72,band:0x20282d,ground:0x070b0f}
const SPIN=['·','✢','*','✶','✻','✽','✻','✶','*','✢'],clean=t=>String(t).replace(/\*\*|`|^#+ /gm,'').replace(/\p{Extended_Pictographic}\uFE0F? ?/gu,'').replace(/\n\s*\n/g,'\n').trim(),kept=new WeakMap(),FEW=3
export const took=s=>s<60?zh`${Math.max(1,Math.round(s))} 秒`:zh`${Math.floor(s/60)} 分 ${Math.round(s%60)} 秒`
const mix=(a,b,k)=>[16,8,0].reduce((v,s)=>v|Math.round((a>>s&255)*k+(b>>s&255)*(1-k))<<s,0)
// what was said and done, as lines
export function transcript(feed,{K,open=false,live=null,unfold}){const R=[];let run=false
  const of=(f,w,t=f.t,part='')=>{const k=`${w} ${t.length} ${f.n||0}`,m=kept.get(f)||kept.set(f,{}).get(f);if(m[part]?.k===k)return m[part].L;const L=wrap(clean(t),w);m[part]={k,L};return L}
  const gap=()=>{if(R.length)R.push({l:[]})},say=(L,mark,mc,c,o={})=>L.forEach((t,i)=>R.push({l:[...(i||!mark?[]:[[0,mark,mc]]),[2,t,c,o.bold]],bg:o.bg,hit:o.hit})),under=(L,c,first=true)=>L.forEach((t,i)=>R.push({l:[...(i||!first?[]:[[2,'⎿',T.dim]]),[5,t,c]]}))
  for(const f of live?[...feed,live]:feed){
    if(f.who==='head'){run=false;gap();f.L.forEach((t,i)=>R.push({l:i?[[2,cut(t,K-2),T.dim]]:[[0,'✻',T.accent],[2,t,T.ink,true]]}))}
    else if(f.who==='think'){run=false;gap();const L=of(f,K-3),o={hit:[[0,K,unfold]]};if(f===live){say([zh('在想…')],'✻',T.accent,T.mid);say(L,'',0,T.dim);continue}
      say([zh`想了 ${took(f.s||1)}`],'✻',T.dim,T.dim,o);const all=open||L.length<=FEW+1;say(all?L:L.slice(0,FEW),'',0,T.dim,o);if(!all)say([zh`… +${L.length-FEW} 行 (ctrl+o 展开)`],'',0,T.faint,o)}
    else if(f.who==='you'){run=false;gap();say(of(f,K-3),'❯',T.mid,T.ink,{bg:T.band})}
    else if(f.who==='it'||f.who==='about'){run=false;gap();say(of(f,K-3),f.who==='it'?'●':'',T.ink,f.who==='it'?T.text:T.mid)}
    else if(f.who==='cmd'){run=false;gap();say([f.t],'❯',T.mid,T.ink,{bg:T.band});under(of(f,K-6,f.r,'r'),T.mid)}
    else if(f.who==='do'&&/用了 .*美元|\btook .*\$\d/.test(f.t)){run=false;gap();say(of(f,K-3),'✻',T.dim,T.dim)}
    else{if(!run&&f.who!=='bad'){gap();say([zh('建造')],'●',T.teal,T.ink,{bold:true})}under(of(f,K-6),f.who==='bad'?T.red:f.who==='grow'?T.text:T.mid,run!=='done');run='done'}}
  return R}
// a row of words with keys among them: 'esc 收起 · …'; each part may do something when it is clicked
export const words=(P,x,most,c)=>{const l=[],hit=[];for(const[i,[t,f,c1]]of P.entries()){const s=i?' · ':'';if(x+len(s+t)>most)break;if(s)l.push([x,s,T.faint]);x+=len(s);l.push([x,t,c1||c]);if(f)hit.push([x,x+len(t),f]);x+=len(t)}return{l,hit}},total=P=>P.reduce((n,[t],i)=>n+len(t)+(i?3:0),0)
// K columns, n lines
export function talk(K,n,s){const B=[],now=s.now||0,rule=c=>({l:[],rule:c||T.faint});let status=null
  if(s.job){const t=s.job.doing+'…',g=now*11%(len(t)+14);let x=2;const l=[[0,SPIN[Math.floor(now*8)%SPIN.length],T.accent]];for(const c of t){l.push([x,c,mix(T.ink,T.accent,Math.max(0,1-Math.abs(x-g)/4))]);x+=len(c)}l.push([x+1,cut(`(${s.job.clock}${s.job.stop?` · ${s.job.stop}`:''})`,K-x-1),T.dim]);status={l}}
  if(s.pick){const p=s.pick,W=Math.min(Math.floor(K*.5),Math.max(...p.rows.map(r=>len(r.name)+(r.now?2:0)))+7+3),room=Math.max(2,Math.min(p.rows.length,n-(p.extra?10:8))),a=Math.max(0,Math.min(p.at-(room>>1),p.rows.length-room))
    B.push({...rule(T.accent),top:true},{l:[[1,p.title,T.accent,true]]},{l:[[1,cut(p.about,K-2),T.dim]]},{l:[]});p.rows.slice(a,a+room).forEach((r,j)=>{const i=a+j,on=i===p.at,num=`${i+1}.`;B.push({l:[on?[1,'❯',T.accent]:!j&&a?[1,'↑',T.dim]:j===room-1&&a+room<p.rows.length?[1,'↓',T.dim]:[1,' ',0],[3,num,T.dim],[4+len(num),cut(r.name,W-5-len(num)-(r.now?2:0)),on?T.accent:r.off?T.dim:T.text],...(r.now?[[5+len(num)+len(r.name),'✓',T.teal]]:[]),[W,cut(r.about||'',K-W-1),T.dim]],hit:[[0,K,r.go]]})})
    if(p.extra)B.push({l:[]},{l:[[1,p.extra[0],T.accent],[3,p.extra[1],T.text],[4+len(p.extra[1]),p.extra[2],T.dim]]});B.push({l:[]},{...words(p.keys,1,K,T.dim)})}
  else{if(s.menu?.length){const M=s.menu,room=Math.min(6,M.length,n-6),k=M.findIndex(q=>q.on),a=Math.max(0,Math.min(k-room+1,M.length-room)),W=Math.max(18,...M.map(q=>len(q.name)+8));for(const q of M.slice(a,a+room)){const c=q.on?T.accent:T.dim;B.push({l:[...(q.on?[[2,'❯',c]]:[]),[4,q.name,c],[W,cut(q.about,K-W),c]],hit:[[0,K,q.go]]})}}
    else{const w=words([[s.note,s.noteGo]],K-len(s.note),K,T.dim);B.push(status&&K-status.l.at(-1)[0]-len(status.l.at(-1)[1])>len(s.note)+3?{l:[...status.l,...w.l],hit:w.hit}:status||w)
      if(s.opts?.length){const O=s.opts,c=Math.max(1,Math.min(3,Math.floor(K/36))),w=Math.floor(K/c),r=Math.ceil(O.length/c);for(let i=0;i<r;i++){const l=[],hit=[];for(let j=0;j<c;j++){const q=O[i*c+j];if(!q)continue;const x=2+j*w,a=q.about?'  '+q.about:'',t=cut(q.name,w-6-len(a));l.push([x,String(i*c+j+1),s.text?T.faint:T.accent],[x+2,t,s.text?T.faint:T.text],[x+2+len(t),a,s.text?T.faint:T.dim]);hit.push([x,x+w-2,q.go])}B.push({l,hit})}}}
    B.push(rule());const L=wrap(s.text,K-4).slice(-Math.max(1,Math.min(6,n-5)));if(s.text)L.forEach((t,i)=>B.push({l:[...(i?[]:[[0,'❯',T.mid]]),[2,t,s.menu?T.accent:T.ink]],...(i===L.length-1?{cur:2+len(t)}:{})}));else B.push({l:[[0,'❯',T.mid],[2,cut(s.empty,K-3),T.faint]],cur:2,over:len([...s.empty][0]||' ')});B.push(rule())
    if(s.said)B.push({l:[[2,cut(s.said,K-2),T.accent]]});else if(s.help){const c=Math.max(1,Math.min(3,Math.floor(K/30))),w=Math.floor((K-2)/c),r=Math.ceil(s.help.length/c);for(let i=0;i<r;i++)B.push({l:Array.from({length:c},(_,j)=>s.help[j*r+i]).flatMap((t,j)=>t?[[2+j*w,cut(t,w-2),T.dim]]:[])})}
    else{const right=words(s.right,K-total(s.right),K,T.dim),left=words(s.left,2,K-total(s.right)-2,T.dim);B.push(total(s.right)+20<K||!s.left.length?{l:[...left.l,...right.l],hit:[...left.hit,...right.hit]}:left)}}
  const room=Math.max(0,n-B.length-1),R=transcript(s.feed,{K,open:s.open,live:s.live,unfold:s.unfold}),up=Math.max(0,Math.min(s.up,R.length-room)),V=R.slice(Math.max(0,R.length-up-room),R.length-up);while(V.length<n-B.length-(s.low?1:0))s.low?V.unshift({l:[]}):V.push({l:[]});if(s.low)V.push({l:[]});if(up){const t=zh`↓ 下面还有 ${up} 行`;V[s.low?V.length-1:Math.max(0,room-1)]={l:[[K-len(t),t,T.accent]],hit:[[0,K,s.down]]}}
  return{lines:[...V,...B].slice(0,n),up,said:n-B.length}}
