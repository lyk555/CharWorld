// What the pages under the picture tell of: the keys, the book (what happened, who lives here, oneself), and what is called out as it happens.
import {zh} from './engine/tongue.mjs'
const SEVEN=86400
export const clockOf=t=>{const h=(t%SEVEN+SEVEN)%SEVEN/3600;return`${String(Math.floor(h)).padStart(2,'0')}:${String(Math.floor(h%1*60)).padStart(2,'0')}`},dayOf=t=>Math.floor(t/SEVEN)+1
// ---- the keys
export const KEYS=()=>[[zh('走'),[[zh('方向键'),zh('走，wasd 也行')],['r',zh('快走、慢走，或按住 shift')],['q e',zh('转着看')],[zh('滚轮 + -'),zh('远近')],[zh('空格'),zh('站住')]]],[zh('做'),[['f',zh('做手边的事：上车、开门')],['g',zh('手边能做的都列出来')],[zh('回车'),zh('跟身边的人说话')],['x z',zh('飞的时候升、降')],['t',zh('快进到早上、中午、晚上')]]],[zh('看'),[['j',zh('册子：见闻、居民、我')],['tab',zh('册子里换页')],['n',zh('名字显示、不显示')],['F2',zh('字的大小')]]],[zh('造'),[['b',zh('指一处来造，点一下也行')],['/',zh('指令')],['o',zh('走到边上：往外造一块（花钱）')],['esc',zh('全景：改整个地方')],['m',zh('居民用模型想事（花钱）')]]]]
// ---- the book
export const PAGES=()=>[zh('见闻'),zh('居民'),zh('我')],GROUPS=()=>[['',zh('全部')],['grave',zh('要紧的')],['mine',zh('我的')],['ties',zh('人情')],['trade',zh('营生')],['town',zh('镇上')],['beast',zh('动物')],['sky',zh('天气')],['talks',zh('闲话')]],WHO=()=>[zh('所有人'),zh('认识的'),zh('近处的')]
export const book={page:0,group:0,who:0,at:0,top:0,find:'',news:null,folk:null,card:null,sheet:null,seen:0,up:0}
// what the page lists, the newest first; people: those who are looked for
export const listed=me=>book.page===0?[...(book.news?.all||[])].reverse():book.page===1?(book.folk||[]).filter(p=>(!book.find||(p.name+p.who+p.doing).toLowerCase().includes(book.find.toLowerCase()))&&(book.who!==1||p.met)&&(book.who!==2||me&&Math.hypot(p.at[0]-me[0],p.at[2]-me[2])<40)).map(p=>({...p,far:me?Math.hypot(p.at[0]-me[0],p.at[2]-me[2]):0})).sort((a,b)=>book.who===2?a.far-b.far:(b.met-a.met)||a.name.localeCompare(b.name,'zh')):[]
// ---- what is called out over the picture as it happens: a few lines, each for as long as it takes to read
export const calls=[],recent=[];let past=[];const LAST=[7,9,12,18]
export function call(h,t){const same=calls.find(c=>c.h.text===h.text);if(same){same.n++;same.until=t+LAST[h.level];const r=recent.findLast(r=>r.h===same.h);if(r){r.n++;r.until=same.until}return}recent.push({h,n:1,until:t+LAST[h.level]+Math.min(6,h.text.length/12)});if(recent.length>20)recent.shift();calls.push({h,n:1,since:0,until:0})}
// while hours fly by only the grave is called out; what came of them is said when they are over
export function happened(h,fast,t){if(fast&&h.level<3)past.push(h);else{if(fast)past.push(h);call(h,t)}}
export function over_(hours,t){const P=past.filter(h=>h.kind!=='sky'||h.level);past=[];if(!P.length)return'';const n=P.length,L=P.filter(h=>h.level<3).sort((a,b)=>b.level-a.level||b.t-a.t).slice(0,2);call({text:zh`过去的 ${hours} 出了 ${n} 件事`,keys:zh('，按 J 看'),level:1},t);for(const h of L)if(n>1||h.level)call(h,t);return n}
export function shown(t,most){for(const c of calls)if(!c.since&&calls.filter(q=>q.since).length<most){c.since=t;c.until=t+LAST[c.h.level]+Math.min(6,c.h.text.length/12)}for(let i=calls.length-1;i>=0;i--)if(calls[i].since&&t>calls[i].until)calls.splice(i,1);if(calls.length>12)calls.splice(3,calls.length-12);return calls.filter(c=>c.since)}
export const quiet=()=>{calls.length=recent.length=0;past=[]}
