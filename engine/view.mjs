// Where one looks from: always the same height of the eye, any side. The arrays are changed in place, so that everybody who holds them sees the turn.
import {TAU} from './solid.mjs'
export const R=[0,0,0],U=[0,0,0],V=[0,0,0],LOW=.5,FLAT=.8660254
// how far back the rays begin: behind everything there is
export let FAR=170;export const widen=v=>{FAR=v}
export const look={yaw:0,c:0,s:0}
// yaw 0 looks from +x +z; turning by TAU/4 brings the +x and -z sides to the front
export function turn(yaw){yaw=((yaw%TAU)+TAU)%TAU;const a=yaw+TAU/8,c=Math.cos(a),s=Math.sin(a);look.yaw=yaw;look.c=c;look.s=s;R[0]=s;R[2]=-c;U[0]=-LOW*c;U[1]=FLAT;U[2]=-LOW*s;V[0]=-FLAT*c;V[1]=-LOW;V[2]=-FLAT*s}
turn(0)
export const dot=(a,x,y,z)=>a[0]*x+a[1]*y+a[2]*z,scr=(x,y,z,cw)=>[dot(R,x,y,z)/cw,-dot(U,x,y,z)/(2*cw)]
// right and forward on the screen, as a direction on the ground
export const ground=(r,f)=>[r*look.s-f*look.c,-r*look.c-f*look.s]
// which of eight ways somebody who faces yaw is seen to look (0 at the eye, 2 to the right, 4 away); on the edge between two it stays as it was
export function way(e,yaw,slot='dir'){const x=Math.sin(yaw),z=Math.cos(yaw),a=Math.atan2(R[0]*x+R[2]*z,-(V[0]*x+V[2]*z)/FLAT)/TAU*8,was=e[slot];if(was!==undefined){let d=(a-was)%8;if(d>4)d-=8;if(d<-4)d+=8;if(Math.abs(d)<.66)return was}return e[slot]=((Math.round(a)%8)+8)%8}
const norm=a=>{const n=Math.hypot(...a);return a.map(v=>v/n)}
export const MOODS=[
 {name:'月夜',sun:norm([-.42,.56,.72]),col:[.88,.99,1.06],amb:[.17,.21,.255],fire:.8,glow:.5,back:[4,7,10],tint:[.96,1,1]},
 {name:'黄昏',sun:norm([-.5,.38,.78]),col:[1.25,.80,.48],amb:[.19,.19,.26],fire:.75,glow:.85,back:[20,14,22],tint:[1.03,.98,.98]},
 {name:'清晨',sun:norm([.78,.46,.42]),col:[1.1,.92,.72],amb:[.2,.25,.31],fire:.4,glow:.4,back:[22,28,34],tint:[1,1.01,1.02]},
 {name:'正午',sun:norm([.32,.8,.52]),col:[1.2,1.13,1.0],amb:[.25,.3,.36],fire:.15,glow:.2,back:[26,34,38],tint:[1,1,1]}]
MOODS.forEach((m,i)=>m.key=i)
