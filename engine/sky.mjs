// The light of an hour of the day in a season, under the clouds there are: what MOODS (view.mjs) says of four hours, for all of them.
import {MOODS} from './view.mjs'
const mix=(a,b,k)=>a+(b-a)*k,mixes=(a,b,k)=>a.map((v,i)=>mix(v,b[i],k)),unit=a=>{const n=Math.hypot(...a);return a.map(v=>v/n)},ease=k=>{k=Math.max(0,Math.min(1,k));return k*k*(3-2*k)}
const[NIGHT,DUSK,DAWN,NOON]=MOODS
// when the sun comes up and goes down; season: 0 spring, 1 summer, 2 autumn, 3 winter
export const sunHours=season=>{const half=6.3+(season===undefined||season===null?0:Math.sin(season*Math.PI/2)*1.9);return[12-half,12+half]}
export function skyAt(hour,season,w={}){const[up,down]=sunHours(season),f=(hour-up)/(down-up),h=Math.min(Math.abs(hour-up),Math.abs(hour-down),24-Math.abs(hour-up),24-Math.abs(hour-down)),day=f>0&&f<1,cloud=w.cloud||0
  // the sun goes from +x over the front to -x; the moon stands still. As one goes and the other comes there is little of either
  const a=f*Math.PI,low=season===undefined||season===null?.86:.72+.16*Math.sin(season*Math.PI/2),dir=day?unit([Math.cos(a)*.82,.34+Math.sin(a)*low*.75,.5]):NIGHT.sun,step=60,sun=unit(dir.map(v=>Math.round(v*step)/step||0))
  const high=day?ease(h/2.6):0,edge=f<.5?DAWN:DUSK,deep=day?0:ease(h/1.5),L=k=>day?mixes(edge[k],NOON[k],high):mixes(DUSK[k],NIGHT[k],deep),N=k=>day?mix(edge[k],NOON[k],high):mix(DUSK[k],NIGHT[k],deep)
  let col=L('col'),amb=L('amb');const dim=ease(h/(day?.7:1));col=col.map(v=>v*mix(.12,1,dim));if(!day||h<.6)amb=amb.map(v=>v*mix(.92,1,dim))
  // clouds take the sun away and give a grey light from everywhere
  const g=(col[0]+col[1]+col[2])/3;col=col.map((v,i)=>mix(v,g,cloud*.7)*(1-.62*cloud));const grey=(amb[0]+amb[1]+amb[2])/3;amb=amb.map((v,i)=>mix(v,grey*[.95,1,1.06][i],cloud*.6)*(1+(day?1.15*dim:.1)*cloud-.35*(w.rain||0)))
  return{name:'',key:sun.join(),sun,col,amb,fire:mix(N('fire'),Math.max(N('fire'),.45),cloud*.8),glow:N('glow'),back:L('back'),tint:L('tint')}}
