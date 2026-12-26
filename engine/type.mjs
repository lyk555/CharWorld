// Letters laid over a picture of the world: solid strokes, dots two wide and three high in each cell (sextant characters), code 128 + the six dots.
// (Strokes made of whole characters were tried: with cells of 5 x 10 pixels the holes in the characters are wider than the strokes, nobody can read them.)
// On a screen of very small characters all that is written comes in three sizes: a Chinese letter is 6, 8 or 10 cells wide and 4, 4 or 5 high.
import fs from 'fs'
const file=n=>JSON.parse(fs.readFileSync(new URL(n,import.meta.url),'utf8')),KIND={6:['dots',0,3,4],8:['letters',0,4,4],10:['letters',2,5,5]},D={}
export const SIZES=[6,8,10];let N=0;
// where the terminal shows real letters (panel.mjs), words on the picture are not drawn here but noted in tags; r: how wide half a Chinese letter and how high a line is, in pixels
let R_=null;export const tags=[],real=r=>{R_=r;tags.length=0},isReal=()=>!!R_;const half=c=>c.codePointAt(0)>=0x1100?2:1
const known=new Map()
// the size that is wished for, or the largest below it that the screen has room for; false: not even the smallest
export const fineFor=(cols,rows,want=8)=>(N=SIZES.findLast(n=>n<=want&&cols>=25*n&&rows>=16*KIND[n][3])||0)>0,em=()=>R_?Math.round(R_.cw*.4):N||8,isFine=()=>N>0
// the marks of a talk, drawn here: a dot, the hook a result hangs on, a star with a few rays more each time. (Dots are 2.5 x 3.3 pixels: r and the rays are in pixels.)
const STAR={'✢':[4,.55],'✳':[6,.75],'✶':[6,.95],'✻':[8,1],'✽':[8,.8]},own=(c,n,h)=>{const W=n*2,H=h*3,u=n*5,on=(x,y)=>{const a=(x+.5-W/2)*2.5,b=(y+.5-H/2)*10/3,r=Math.hypot(a,b)
  if(c==='●')return r<=u*.2;if(c==='⎿')return x>=W*.25&&x<W*.25+2&&y<=H*.55||y===Math.floor(H*.55)&&x>=W*.25&&x<W*.8;const[k,q]=STAR[c],t=Math.atan2(a,b)/Math.PI*k/2;return r<=u*.09||r<=u*.36*q&&Math.abs(t-Math.round(t))*Math.PI*2/k*r<=2.1};return Array.from({length:H},(_,y)=>Array.from({length:W},(_,x)=>on(x,y)))}
// the cells of a letter: 0 nothing, or 128 + its dots
export function dotsOf(c){const n=N||8,k=n+c;let g=known.get(k);if(g)return g;const[f,i,d,h]=KIND[n];if(c==='●'||c==='⎿'||STAR[c]){const D=own(c,n,h),M=new Uint8Array(n*h);for(let y=0;y<h*3;y++)for(let x=0;x<n*2;x++)if(D[y][x]){const q=Math.floor(y/3)*n+(x>>1);M[q]=(M[q]||128)+(1<<(y%3*2+(x&1)))}g={n,h,M};known.set(k,g);return g}const t=(D[f]??=file(`./${f}.json`))[c];if(c===' '||!t){g={n:c===' '?n>>1:n,h,M:null};known.set(k,g);return g}
  const w=Math.ceil(t[i]/2),b=d*4,M=new Uint8Array(w*h),R=[];for(let r=0;r<h*3;r++)R.push(parseInt(t[i+1].slice(r*d,r*d+d),16));for(let y=0;y<h;y++)for(let x=0;x<w;x++){let m=0;for(let q=0;q<6;q++)if(R[y*3+(q>>1)]>>(b-1-x*2-(q&1))&1)m|=1<<q;M[y*w+x]=m&&128+m}g={n:w,h,M};known.set(k,g);return g}
export function write(P,Q,cols,rows,s,x,y,col,a=1){for(const c of s){const g=dotsOf(c);if(g.M)for(let j=0;j<g.h;j++){const Y=y+j;if(Y<0||Y>=rows)continue;for(let i=0;i<g.n;i++){const m=g.M[j*g.n+i],X=x+i;if(m&&X>=0&&X<cols&&(a>=1||hash(X,Y)<a))P[Y*cols+X]=(m<<24|col)>>>0}}x+=g.n}return x}
export const SIX=Array.from({length:64},(_,m)=>Buffer.from(m===0?' ':m===63?'█':m===21?'▌':m===42?'▐':String.fromCodePoint(0x1fb00+m-1-(m>21)-(m>42)))),rowsOf=big=>R_?Math.ceil(R_.lh/10):N?KIND[N][3]:big?5:4
const hash=(a,b)=>{const s=Math.sin(a*127.1+b*311.7)*43758.5453;return s-Math.floor(s)},dark=(v,k)=>((v>>16&255)*k<<16|(v>>8&255)*k<<8|(v&255)*k)>>>0
// (a world brings the letters of the names in it; what else is said on the picture is looked up)
const letterOf=(L,c)=>L[c]||(c===' '?null:(D.letters??=file('./letters.json'))[c])
export const widthOf=(L,s,big)=>R_?Math.ceil([...s].reduce((n,c)=>n+half(c),0)*R_.cw/5)+1:N?[...s].reduce((n,c)=>n+dotsOf(c).n,0):[...s].reduce((n,c)=>n+(letterOf(L,c)?.[big?2:0]>>1||4),0)
// a below 1: that share of the dots, for a name that comes or goes; shade: what is left of the picture behind; skip(q): cells that stay as they are
export function lay(P,Q,cols,rows,L,s,x,y,col,{big=false,a=1,shade=.45,skip,one}={}){if(R_){if(s&&a>.1)tags.push({x:Math.round(x),y:Math.round(y),s,col,a:Math.ceil(a*4)/4,w:widthOf(L,s),h:rowsOf(),one});return}const w=widthOf(L,s,big),h=rowsOf(big),H=h*3,W=big?20:16,dw=W/4
  for(let j=-1;j<=h;j++)for(let i=-3;i<w+3;i++){const X=x+i,Y=y+j;if(X<0||Y<0||X>=cols||Y>=rows)continue;const q=Y*cols+X;if(!N&&skip&&skip(q))continue;const e=Math.min(1,(i+4)/4,(w+3-i)/4,j<0||j===h?.5:1),k=1-(1-(N?shade*.45:shade))*a*e;P[q]=((P[q]&0xff000000)|dark(P[q]&0xffffff,k))>>>0;Q[q]=dark(Q[q],k)}
  if(N){write(P,Q,cols,rows,s,x,y,col,a);return}
  let u=0;for(const c of s){const g=letterOf(L,c);if(!g){u+=4;continue}const n=g[big?2:0]>>1,t=g[big?3:1],R=[];for(let r=0;r<H;r++)R.push(parseInt(t.slice(r*dw,r*dw+dw),16))
    for(let j=0;j<h;j++)for(let i=0;i<n;i++){let m=0;for(let b=0;b<6;b++)if(R[j*3+(b>>1)]>>(W-1-i*2-(b&1))&1&&(a>=1||hash((x+u+i)*2+b,y+j)<a))m|=1<<b;if(!m)continue;const X=x+u+i,Y=y+j;if(X<0||Y<0||X>=cols||Y>=rows)continue;const q=Y*cols+X;if(skip&&skip(q))continue;P[q]=((128+m)<<24|col)>>>0}u+=n}}
