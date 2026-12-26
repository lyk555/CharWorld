// The language of the interface: Chinese, or English (settings.json, "ui"; /language). What is in a world is in the world's own (life/src/GenerationGame.GameText/Tongue.cs).
// Chinese stays written in the code and is itself the key; the English is in en.json beside this, as {"中文":"English"}, so in Chinese every word is as it was.
//   zh('走')                    the words
//   zh`${n} 栋房子，${m} 间屋`    with something in them: the key is "{0} 栋房子，{1} 间屋", and the English may put them in another order
// In the English: {0} as it is, {0#building|buildings} the one word or the other by the number, {0^} beginning with a capital, {0_} without one.
// It is asked for when it is shown, never once at the beginning: the language may change while the window is open. `node words.mjs` says what has no English yet.
import fs from 'fs'
let table=null,words=null
export let ui='zh'
export const speak=l=>{ui=l==='en'?'en':'zh';words=ui==='en'?table??=JSON.parse(fs.readFileSync(new URL('./en.json',import.meta.url),'utf8')):null}
export const keyOf=t=>t.reduce((a,s,i)=>a+(i?`{${i-1}}`:'')+s,''),known=new WeakMap()
const put=(t,x)=>t.replace(/\{(\d+)(?:#([^|}]*)\|([^}]*)|([\^_]))?\}/g,(m,i,one,many,up)=>{const v=x[i];if(many!==undefined)return Math.abs(parseFloat(v))===1?one:many;const s=String(v);return up?(up==='^'?s.charAt(0).toUpperCase():s.charAt(0).toLowerCase())+s.slice(1):s})
// (an English name in a Chinese sentence stands a little apart: 跟 Mary Pike 说话)
const apart=(a,b)=>/[\u4e00-\u9fff]$/.test(a)&&/^[A-Za-z]/.test(b)||/[A-Za-z]$/.test(a)&&/^[\u4e00-\u9fff]/.test(b)?a+' '+b:a+b,plain=(t,x)=>t.reduce((a,s,i)=>i?apart(apart(a,String(x[i-1])),s):s,'')
export function zh(t,...x){if(typeof t==='string')return words?words[t]??t:t;if(!words)return plain(t,x);let k=known.get(t);if(k===undefined)known.set(t,k=keyOf(t));const w=words[k];return w===undefined?plain(t,x):put(w,x)}
// among a sentence's parts (names of buildings, of people)
export const listed=L=>L.join(ui==='en'?', ':'、')
if(process.env.CHARWORLD_UI)speak(process.env.CHARWORLD_UI)
