// Solids seen along one direction, and what they are made of. Metres; y is up; the eye looks from +x +z downward.
import {inBrick,onLand,strike} from './melt.mjs'
export const PI=Math.PI,TAU=PI*2,Q=Math.SQRT1_2
export const clamp=(x,a,b)=>x<a?a:x>b?b:x,mix=(a,b,t)=>a+(b-a)*t
export const hash=(a,b=0,c=0)=>{let h=Math.imul(a|0,374761393)^Math.imul(b|0,668265263)^Math.imul(c|0,2147483647-1e6|0);h=Math.imul(h^(h>>>13),1274126177);return((h^(h>>>16))>>>0)/4294967296}
export const noise=(x,y)=>{const i=Math.floor(x),j=Math.floor(y);let u=x-i,v=y-j;u=u*u*(3-2*u);v=v*v*(3-2*v);return mix(mix(hash(i,j),hash(i+1,j),u),mix(hash(i,j+1),hash(i+1,j+1),u),v)}
export const prims=[],lights=[],flames=[],halls=[],items=[],rooms=[],marks=[],MT={}
// ---- placing: everything is written around its own origin, front toward +z, and set down turned (degrees); places nest
const T0={O:[0,0,0],C:1,S:0,G:0};let {O,C,S,G}=T0
export function here(x,y,z,turn,fn){const k=[O,C,S],w=W(x,y,z),c=Math.cos(turn*PI/180),s=Math.sin(turn*PI/180);O=w;const c1=C*c-S*s,s1=S*c+C*s;C=Math.abs(c1)<1e-9?0:c1;S=Math.abs(s1)<1e-9?0:s1;try{return fn()}finally{[O,C,S]=k}}
export function group(name,fn){G=halls.push({name,x:O[0],y:O[1],z:O[2],C,S});try{fn()}finally{G=0}return halls.length}
export const W=(x,y,z)=>[O[0]+x*C+z*S,O[1]+y,O[2]-x*S+z*C]
export const facing=(turn=0)=>{const t=Math.atan2(S,C)+turn*PI/180;return Math.round(((t%TAU+TAU)%TAU)*180/PI)}
export const room=(name,x0,z0,x1,z1,y=0,h=3)=>{const c=W((x0+x1)/2,y,(z0+z1)/2);rooms.push({name:String(name||''),g:G,x:c[0],y:c[1],z:c[2],C,S,hw:Math.abs(x1-x0)/2,hd:Math.abs(z1-z0)/2,h});return rooms.length-1}
export const mark=(kind,x,y,z,turn=0,o)=>{marks.push({kind,g:G,p:W(x,y,z).map(v=>+v.toFixed(2)),turn:facing(turn),...o})}
// something of its own that one can take up and carry off: the solids written in fn are it
export const loose=(kind,fn)=>{const a=prims.length;fn();if(prims.length>a&&!mass)items.push({t:'good',kind,g:G,a,b:prims.length,p:W(0,0,0).map(v=>+v.toFixed(2)),turn:facing()})}
function add(p,x,y,z,o){const w=W(x,y,z);Object.assign(p,{ox:w[0],oy:w[1],oz:w[2],g:G,floor:false,holes:null,m2:null},o)
  let M=[C,0,-S,0,1,0,S,0,C];if(o?.R){const R=o.R,A=M;M=[];for(let r=0;r<3;r++)for(let c=0;c<3;c++)M.push(R[r*3]*A[c]+R[r*3+1]*A[3+c]+R[r*3+2]*A[6+c])}
  p.M=M;finish(p);if(o?.R)p.tilt=Math.abs(M[4])<.9999?1:0;if(![p.ox,p.oy,p.oz,...p.bb].every(Number.isFinite))throw new Error('a size or a position is not a number: '+(p.m||''));delete p.R;
  if(mass&&!p.leaf)return part(p,o);if(o?.twist||o?.bend||o?.round)return melt({k:0,floor:p.floor,soft:p.soft},()=>part(p,o));p.id=prims.push(p)-1;return p}
// ---- melted together: what is written inside becomes the pieces of one solid (engine/melt.mjs). k: how far the pieces flow into each other
let mass=null,cutting=false,G2=0
export function melt(o,fn){if(mass)return fn();const at=[O,C,S],m=mass={bits:[],k:o.k??.3,at};try{fn()}finally{mass=null}const B=m.bits;if(!B.some(b=>!b.cut))return;const lb=[1e9,1e9,1e9,-1e9,-1e9,-1e9],a=Math.min(3,o.rough||0),e=m.k/4+a+.02;for(const b of B)if(!b.cut)for(let k=0;k<3;k++){lb[k]=Math.min(lb[k],b.bb[k]-e);lb[k+3]=Math.max(lb[k+3],b.bb[k+3]+e)}for(const b of B)delete b.bb
  const s=o.grain||Math.max(.6,a*5),p={k:3,bits:B,lb,m:B.find(b=>!b.cut).m,ox:at[0][0],oy:at[0][1],oz:at[0][2],M:[at[1],0,-at[2],0,1,0,at[2],0,at[1]],g:G,floor:o.floor!==false,soft:!!o.soft,holes:null,m2:null,...(a?{rough:{a,s,sure:1/(1+3*a/s)}}:{})};finish(p);if(!p.bb.every(Number.isFinite))throw new Error('melt: a size or a position is not a number');p.id=prims.push(p)-1;return p}
// the edge of what is carved is only a little round: as soft as the melting itself it would eat through a thin wall from both sides
export function carve(o,fn){if(typeof o==='function')[o,fn]=[{},o];if(!mass)throw new Error('carve(()=>{…}) stands inside melt: it takes away from what is melted there');const was=cutting;cutting={k:o?.k??Math.min(.2,mass.k*.3)};try{fn()}finally{cutting=was}}
// pieces written in fn that belong to one line, and touch each other without a swelling
let line=0;export function lineOf(fn){const was=line;line=++G2;try{fn()}finally{line=was}}
function part(p,o={}){if(p.holes)throw new Error('inside melt (and with twist, bend or round) a box has no `open`: carve(()=>{…}) makes the holes')
  const[Q,c,s]=mass.at,F=[c,0,-s,0,1,0,s,0,c],D=[p.ox-Q[0],p.oy-Q[1],p.oz-Q[2]],at=[0,1,2].map(r=>F[r*3]*D[0]+F[r*3+1]*D[1]+F[r*3+2]*D[2]),M=[];for(let r=0;r<3;r++)for(let k=0;k<3;k++)M.push(p.M[r*3]*F[k*3]+p.M[r*3+1]*F[k*3+1]+p.M[r*3+2]*F[k*3+2])
  const l=p.lb,H=Math.max(.05,p.k===2?p.ry:p.h||l[4]),wide=Math.max(Math.hypot(Math.max(-l[0],l[3]),Math.max(-l[2],l[5])),.05),b={t:p.k===5?3:p.k,o:at,M,m:p.m||null,k:mass.k,g:line||++G2,round:Math.max(0,o.round||0),sure:1};if(cutting){b.cut=1;b.k=cutting.k}if(p.c)b.c=p.c;if(p.tint)b.tint=p.tint
  if(p.k===0)b.pl=p.pl;else if(p.k===1){b.r0=p.r0;b.r1=p.r1;b.h=p.h;if(p.f)b.sides=p.f}else if(p.k===2){b.r0=p.rx;b.r1=p.rz;b.h=p.ry;if(p.lo===0)b.half=1}else{b.r0=p.r0;b.r1=p.r1;b.h=p.h;b.flat=p.flat;b.B=(p.r0-p.r1)/Math.max(p.h,1e-6);if(Math.abs(b.B)>=1){b.h=0;b.r0=b.r1=Math.max(p.r0,p.r1);b.B=0}b.A=Math.sqrt(1-b.B*b.B);b.sure=Math.min(1,p.flat)}
  let grow=0;if(o.twist){b.twist=o.twist*PI/180/H;b.sure/=Math.sqrt(1+(b.twist*wide)**2);grow=1}
  let pts=[];for(let i=0;i<=(o.bend||o.twist?10:1);i++){const y=l[1]+(l[4]-l[1])*i/(o.bend||o.twist?10:1);for(const x of grow?[-wide,wide]:[l[0],l[3]])for(const z of grow?[-wide,wide]:[l[2],l[5]])pts.push([x,y,z])}
  if(o.bend){const q=Math.max(-170,Math.min(170,o.bend))*PI/180;b.bend=q/H;const R=H/Math.abs(q),g=Math.sign(q);if(wide>R*.92)throw new Error(`bend:${o.bend} is too much for something ${(wide*2).toFixed(1)} m wide and ${H.toFixed(1)} m long: it would fold into itself`);b.sure*=(R-wide)/R;pts=pts.map(([x,y,z])=>[(R-(R-x*g)*Math.cos(y/R))*g,(R-x*g)*Math.sin(y/R),z])}
  b.bb=[1e9,1e9,1e9,-1e9,-1e9,-1e9];for(const[x,y,z]of pts)for(let k=0;k<3;k++){const v=at[k]+M[k]*x+M[3+k]*y+M[6+k]*z;b.bb[k]=Math.min(b.bb[k],v);b.bb[k+3]=Math.max(b.bb[k+3],v)}
  mass.bits.push(b);return b}
// a stretch of a tube from a to b, ra and rb thick; flat: how high its section is for its width
export const stretch=(a,b,ra,rb,flat,m,o)=>{const d=[b[0]-a[0],b[1]-a[1],b[2]-a[2]],h=Math.hypot(...d),Y=h>1e-6?d.map(v=>v/h):[0,1,0],q=Math.hypot(Y[0],Y[2]),X=q>1e-3?[-Y[2]/q,0,Y[0]/q]:[1,0,0],Z=[X[1]*Y[2]-X[2]*Y[1],X[2]*Y[0]-X[0]*Y[2],X[0]*Y[1]-X[1]*Y[0]],r=Math.max(ra,rb);return{R:[...X,...Y,...Z],h,r,put:()=>add({k:5,r0:ra,r1:rb,h,flat,lb:[-r,-r,-r*flat,r,h+r,r*flat],m},a[0],a[1],a[2],{...o,R:[...X,...Y,...Z]})}}
export function finish(p){const M=p.M,b=p.lb;p.bb=[1e9,1e9,1e9,-1e9,-1e9,-1e9];for(let i=0;i<8;i++){const x=b[i&1?3:0],y=b[i&2?4:1],z=b[i&4?5:2],w=[p.ox+M[0]*x+M[3]*y+M[6]*z,p.oy+M[1]*x+M[4]*y+M[7]*z,p.oz+M[2]*x+M[5]*y+M[8]*z];for(let k=0;k<3;k++){p.bb[k]=Math.min(p.bb[k],w[k]);p.bb[k+3]=Math.max(p.bb[k+3],w[k])}}}
export const rotX=a=>{const c=Math.cos(a),s=Math.sin(a);return[1,0,0,0,c,s,0,-s,c]},rotZ=a=>{const c=Math.cos(a),s=Math.sin(a);return[c,s,0,-s,c,0,0,0,1]},rotY=a=>{const c=Math.cos(a),s=Math.sin(a);return[c,0,-s,0,1,0,s,0,c]}
export const mulR=(R,A)=>{const M=[];for(let r=0;r<3;r++)for(let c=0;c<3;c++)M.push(R[r*3]*A[c]+R[r*3+1]*A[3+c]+R[r*3+2]*A[6+c]);return M}
const cvx=(pl,lb)=>({k:0,pl:pl.flatMap(([x,y,z,c])=>{const n=Math.hypot(x,y,z)||1;return[x/n,y/n,z/n,c/n]}),n:pl.length,lb})
export const box=(x,y,z,w,h,d,m,o)=>add({...cvx([[1,0,0,w/2],[-1,0,0,w/2],[0,0,1,d/2],[0,0,-1,d/2],[0,1,0,h],[0,-1,0,0]],[-w/2,0,-d/2,w/2,h,d/2]),hw:w/2,hd:d/2,h,m},x,y,z,o)
// walls leaning in: bottom w x d, top a x b
export const taper=(x,y,z,w,h,d,a,b,m,o)=>add({...cvx([[h,(w-a)/2,0,h*w/2],[-h,(w-a)/2,0,h*w/2],[0,(d-b)/2,h,h*d/2],[0,(d-b)/2,-h,h*d/2],[0,1,0,h],[0,-1,0,0]],[-w/2,0,-d/2,w/2,h,d/2]),hw:w/2,hd:d/2,h,m},x,y,z,o)
export const gable=(x,y,z,w,h,d,m,o)=>add({...cvx([[h,w/2,0,h*w/2],[-h,w/2,0,h*w/2],[0,0,1,d/2],[0,0,-1,d/2],[0,-1,0,0]],[-w/2,0,-d/2,w/2,h,d/2]),hw:w/2,hd:d/2,h,m,gab:true},x,y,z,o)
export const lean=(x,y,z,w,h0,h1,d,m,o)=>add({...cvx([[1,0,0,w/2],[-1,0,0,w/2],[0,0,1,d/2],[0,0,-1,d/2],[(h0-h1)/w,1,0,(h0+h1)/2],[0,-1,0,0]],[-w/2,0,-d/2,w/2,Math.max(h0,h1),d/2]),hw:w/2,hd:d/2,h:Math.max(h0,h1),m},x,y,z,o) // h0 at -x, h1 at +x
export const cone=(x,y,z,r0,r1,h,m,o)=>{const r=Math.max(r0,r1);return add({k:1,r0,r1,h,lb:[-r,0,-r,r,h,r],m},x,y,z,o)}
export const dome=(x,y,z,r,ry,m,o)=>add({k:2,rx:r,ry,rz:r,lo:0,lb:[-r,0,-r,r,ry,r],m},x,y,z,o)
export const ball=(x,y,z,r,ry,m,o)=>add({k:2,rx:r,ry,rz:r,lo:-1e9,lb:[-r,-ry,-r,r,ry,r],m},x,y,z,o)
export const light=(x,y,z,c,r,o)=>{lights.push({p:W(x,y,z),c,r,g:G,...o})}
export const flame=(x,y,z,s=1)=>{flames.push({p:W(x,y,z),s,g:G})}
// ---- openings in a wall: shapes drawn on its face
export const inShape=(s,u,v)=>{u=Math.abs(u-s.u);v-=s.v;if(s.k==='o')return u*u+v*v<s.w*s.w;const a=s.w/2;if(u>a||v<0||v>s.h)return false;if(s.k==='|')return true
  if(s.k==='n'){const e=s.h-a;return v<e||u*u+(v-e)*(v-e)<a*a}
  const R=s.w*1.05,e=s.h-Math.sqrt(R*R-(R-a)*(R-a));return v<e||(u+R-a)**2+(v-e)**2<R*R}
const holeAt=(p,x,y,z,ax)=>{const u=ax?z:x,n=ax?x:z,half=ax?p.hw:p.hd;for(const s of p.holes){if((s.ax||0)!==ax||u-s.u>s.w||s.u-u>s.w)continue;if(s.side&&n*s.side<0)continue;if(half-Math.abs(n)>s.deep)continue;if(inShape(s,u,y))return s}return null}
// ---- one ray, one solid. The answer is the distance; how it was struck stays in H
export const H={nx:0,ny:0,nz:0,m:null,s:null,u:0,v:0}
export function hit(p,x,y,z,dx,dy,dz,cut){if(p.k>2)return strike(p,x,y,z,dx,dy,dz,cut)
  if(p.k===0){let a=-1e9,b=1e9,f=-1;const P=p.pl;for(let i=0;i<=p.n;i++){let nx=0,ny=1,nz=0,c=cut;if(i<p.n){const j=i*4;nx=P[j];ny=P[j+1];nz=P[j+2];c=P[j+3]}else if(cut>1e8)break
      const e=nx*dx+ny*dy+nz*dz,q=c-(nx*x+ny*y+nz*z);if(e<-1e-9){const t=q/e;if(t>a){a=t;f=i}}else if(e>1e-9){const t=q/e;if(t<b)b=t}else if(q<0)return 1e9;if(a>=b)return 1e9}
    H.m=null;H.s=null;if(f===p.n){H.nx=0;H.ny=1;H.nz=0;H.m='cap';return a}
    H.nx=P[f*4];H.ny=P[f*4+1];H.nz=P[f*4+2]
    if(p.holes&&H.ny<.3){const ax=Math.abs(H.nx)>.5?1:0;let hx=x+dx*a,hy=y+dy*a,hz=z+dz*a,s=holeAt(p,hx,hy,hz,ax);if(s){const st=.09;let t=a,last=s;for(;;){t+=st;if(t>=b)return s.m?(H.m=s.m,H.s=last,b):1e9
            hx=x+dx*t;hy=y+dy*t;hz=z+dz*t;const q=holeAt(p,hx,hy,hz,ax);if(q){last=q;continue}
            const half=ax?p.hw:p.hd,n=Math.abs(ax?hx:hz);if(half-n>last.deep){H.m=last.m||null;H.s=last;return t} // the back of the opening
            H.s=last;H.m='reveal';const du=(ax?hz:hx)-last.u,vv=hy-last.v;if(vv<.06){H.nx=0;H.ny=1;H.nz=0}else{H.ny=vv>last.h*.75?-.5:0;if(ax){H.nx=0;H.nz=-Math.sign(du)}else{H.nz=0;H.nx=-Math.sign(du)}}return t}}}
    return a}
  if(p.k===1){const h=Math.min(p.h,cut),k=(p.r1-p.r0)/p.h,rh=p.r0+k*h;let best=1e9;H.m=null;H.s=null
    if(dy<0){const t=(h-y)/dy,X=x+dx*t,Z=z+dz*t;if(X*X+Z*Z<rh*rh){H.nx=0;H.ny=1;H.nz=0;if(cut<p.h)H.m='cap';return t}}
    const R=p.r0+k*y,A=dx*dx+dz*dz-k*k*dy*dy,B=x*dx+z*dz-R*k*dy,c=x*x+z*z-R*R,D=B*B-A*c;if(D<0||Math.abs(A)<1e-9)return 1e9;const q=Math.sqrt(D);for(const t of[(-B-q)/A,(-B+q)/A]){const Y=y+dy*t;if(Y<0||Y>h||p.r0+k*Y<0)continue;if(t<best)best=t}
    if(best>1e8)return 1e9;let X=x+dx*best,Z=z+dz*best;if(p.f){const g=TAU/p.f,an=(Math.floor(Math.atan2(X,Z)/g)+.5)*g;X=Math.sin(an);Z=Math.cos(an)}const l=Math.hypot(X,Z)||1,w=1/Math.hypot(1,k);H.nx=X/l*w;H.ny=-k*w;H.nz=Z/l*w;return best}
  if(cut<p.ry)return 1e9
  const a=1/p.rx,b=1/p.ry,c=1/p.rz,X=x*a,Y=y*b,Z=z*c,U=dx*a,V=dy*b,w=dz*c,A=U*U+V*V+w*w,B=X*U+Y*V+Z*w,D=B*B-A*(X*X+Y*Y+Z*Z-1);if(D<0)return 1e9;H.m=null;H.s=null;const q=Math.sqrt(D)
  for(const t of[(-B-q)/A,(-B+q)/A]){const h=y+dy*t;if(h<p.lo-1e-6)continue;const nx=(x+dx*t)*a*a,ny=h*b*b,nz=(z+dz*t)*c*c,l=Math.hypot(nx,ny,nz)||1;H.nx=nx/l;H.ny=ny/l;H.nz=nz/l;return t}return 1e9}
export function within(p,X,Y,Z,e){if(p.k===3)return inBrick(p,X,Y,Z,e);if(p.k===4)return onLand(p,X,Y,Z,e);const M=p.M,a=X-p.ox,b=Y-p.oy,c=Z-p.oz,x=M[0]*a+M[1]*b+M[2]*c,y=M[3]*a+M[4]*b+M[5]*c,z=M[6]*a+M[7]*b+M[8]*c
  if(p.k===0){for(let i=0;i<p.n;i++)if(p.pl[i*4]*x+p.pl[i*4+1]*y+p.pl[i*4+2]*z>p.pl[i*4+3]+e)return false;if(p.holes)for(const s of p.holes)if(!s.m&&inShape(s,s.ax?z:x,y)&&(s.ax?p.hw:p.hd)-Math.abs(s.ax?x:z)<=s.deep+e)return false;return true}
  if(p.k===1)return y>-e&&y<p.h+e&&x*x+z*z<(p.r0+(p.r1-p.r0)*y/p.h+e)**2
  return y>=p.lo-e&&(x/(p.rx+e))**2+(y/(p.ry+e))**2+(z/(p.rz+e))**2<1}
// ---- what things are made of: colour, and light of its own
export const A={r:0,g:0,b:0,e:0}
const set=(r,g,b,k=1)=>{A.r=r*k;A.g=g*k;A.b=b*k}
const blocks=(u,v,bw,bh,dark,vary)=>{const r=Math.floor(v/bh),w=u/bw+(r&1?.5:0),c=Math.floor(w),fu=(w-c)*bw,fv=v-r*bh,j=.035;return(fu<j||fv<j?dark:1)*(1-vary/2+vary*hash(c,r,7))}
const JEWEL=[[1,.16,.12],[.14,.3,1],[1,.7,.14],[.12,.72,.36],[.62,.2,.95],[.2,.62,1]]
export function paint(m,p,x,y,z,wx,wy,wz){A.e=0;const nx=H.nx,ny=H.ny,nz=H.nz;let u,v
  if(p.k===1){u=Math.atan2(x,z)*Math.max(p.r0,p.r1);v=y;if(ny>.95){u=x;v=z}}else if(p.k===2){u=Math.atan2(x,z)*p.rx;v=y}else if(ny>.95||ny<-.95){u=x;v=z}else if(Math.abs(nx)>Math.abs(nz)){u=z;v=y/Math.sqrt(1-ny*ny)}else{u=x;v=y/Math.sqrt(1-ny*ny)}
  const age=.74+.42*noise(wx*.45+wy*.2,wz*.45-wy*.55),fine=.9+.2*noise(u*7,v*7)
  switch(m){
    case'stone':{const s=ny>.95?blocks(u,v,1.1,1.1,.6,.22):blocks(u,v,1.05,.52,.5,.34);set(.68,.63,.54,s*age*fine);break}
    case'dressed':set(.76,.71,.62,age*fine);break
    case'marble':{const s=blocks(u,v,1.6,.8,.7,.14),q=Math.abs(noise(u*.9+v*.5,v*1.3)-.5)<.03?.8:1;set(.87,.84,.77,s*q*(.82+.24*noise(wx*.3,wz*.3+wy*.3)));break}
    case'flute':{const a=Math.atan2(x,z)*10/TAU,f=Math.abs(a-Math.floor(a)-.5)*2;set(.88,.85,.78,(ny>.9?1:.5+.55*Math.sqrt(1-f*f))*(.84+.22*noise(wx,wy*.6)));break}
    case'frieze':{const c=((u%1.3)+1.3)%1.3;if(c<.55){const s=c/.55*3%1;set(.85,.82,.75,s<.3?.5:1)}else{const q=noise(u*4.3,v*4.3);set(.62,.36,.27,.6+.9*q)}break}
    case'ped':{const w=p.hw*(1-y/p.h)-Math.abs(nx>.5||nx<-.5?z:x),e=Math.min(w*p.h/Math.hypot(p.h,p.hw),y);if(e<.3)set(.9,.87,.8);else if(e<.42)set(.4,.38,.36);else{const q=noise(x*2.6,y*2.2),g=noise(x*6,y*6);if(q>.46)set(.86,.82,.74,.65+.6*g);else set(.2,.29,.4)}break}
    case'sand':{const s=blocks(u,v,1.3,.7,.62,.2);set(.8,.64,.42,s*age*fine);break}
    case'glyph':{const s=blocks(u,v,2.2,1.5,.6,.12),a=hash(Math.floor(u*2.6),Math.floor(v*1.9),3),q=hash(Math.floor(u*7.8),Math.floor(v*5.7),5);const on=((v/1.5%1)+1)%1>.18&&a>.42&&q>.42;set(.82,.65,.42,s*age);if(on){const c=hash(Math.floor(u*2.6),Math.floor(v*1.9),9);if(c<.22)set(.62,.26,.16);else if(c<.4)set(.2,.38,.46);else{A.r*=.52;A.g*=.5;A.b*=.48}}break}
    case'band':{const r=Math.floor(v/.8),s=blocks(u,v,.8,.4,.62,.22);if(r%2)set(.66,.36,.26,s*fine);else set(.78,.68,.52,s*fine);break}
    case'slate':{const s=blocks(u,v,.42,.34,.5,.5),l=(v/.34%1+1)%1;set(.33,.38,.46,s*(.72+.45*l)*age*1.15);break}
    case'clay':{const l=(v/.5%1+1)%1,c=Math.abs(((u/.34%1)+1)%1-.5)*2;set(.70,.37,.24,(.62+.45*l)*(.62+.5*(1-c))*(.8+.35*hash(Math.floor(u/.34),Math.floor(v/.5))));break}
    case'copper':{const a=Math.atan2(x,z)*(p.ribs||16)/TAU,f=a-Math.floor(a);set(.36,.60,.53,(f<.12?1.45:.78+.2*noise(u*2,v*2))*age*1.1);break}
    case'gold':set(.98,.72,.26,.75+.4*noise(u*3,v*3));A.e=.05;break
    case'wood':{const c=Math.floor(u/.24),f=u/.24-c;set(.50,.385,.27,(f<.12?.45:1)*(.75+.4*hash(c))*(.85+.3*noise(u*12,v*1.4)));break}
    case'door':{const c=Math.floor(u/.28),f=u/.28-c,b=((v%1.5)+1.5)%1.5<.14;b?set(.3,.28,.26):set(.36,.245,.165,(f<.14?.4:1)*(.8+.3*hash(c)));break}
    case'iron':set(.2,.2,.22);break
    case'red':{const e=Math.abs(p.hw-Math.abs(x))<.22;e?set(.85,.62,.24):set(.62,.09,.1,.85+.3*noise(x*8,z*8));break}
    case'dark':set(.05,.045,.05);break
    case'reveal':set(.52,.48,.42,.8*fine);break
    case'cap':set(.2,.18,.17);break
    case'lamp':set(1,.8,.45);A.e=1.6;break
    case'candle':set(1,.86,.55);A.e=1.2;break
    case'leaf':{const h=hash(wx*9,wy*9,wz*9),c=p.c||[.13,.25,.18];set(c[0],c[1],c[2],.55+.9*h);break}
    case'oak':{const h=hash(wx*9,wy*9,wz*9);set(.20,.29,.17,.55+.9*h);break}
    case'bark':set(.36,.28,.21,.6+.6*noise(u*9,v*2));break
    case'water':set(.1,.25,.34);break
    case'glass':{const s=H.s;let a=(s.ax?z:x)-s.u,b=y-s.v;if(s.k==='o'){const r=Math.hypot(a,b)/s.w,t=Math.atan2(b,a),n=r<.38?8:16,f=((t*n/TAU)%1+1)%1,q=r<.16?0:r<.38?1:r<.68?2:3;if(r>.93||Math.abs(r-.16)<.035||Math.abs(r-.38)<.035||Math.abs(r-.68)<.035||(q&&(f<.11||f>.89))){set(.5,.46,.4,.8)}else{const c=JEWEL[(q*2+Math.floor(t*n/TAU)%2+7)%6];set(c[0],c[1],c[2]);A.e=1.15}}
      else{const w=s.w/2,lead=Math.abs(a)<(s.w>1.3?.07:.0)||Math.abs(Math.abs(a)-w)<.07;if(lead)set(.42,.39,.35,.8);else{const i=Math.floor((a+w)*2.6),j=Math.floor(b*1.9),c=JEWEL[Math.floor(hash(i,j,Math.round(s.u*3))*6)];set(c[0],c[1],c[2]);A.e=.6+.65*hash(i,j,4)}}break}
    case'warm':{const s=H.s,a=(s.ax?z:x)-s.u,b=y-s.v;if(Math.abs(a)<.06||((b%.7)+.7)%.7<.09)set(.3,.24,.18);else{set(1,.66,.28);A.e=.9}break}
    default:{const t=MT[m],c=t&&t.color||p.c||[.7,.7,.7];if(!t){set(c[0],c[1],c[2],p.k===1&&p.folds?.72+.36*Math.sin(Math.atan2(x,z)*p.folds+.6):1);break}
      const w=t.w||1,h=t.h||.5,d=t.dark??.55,vy=t.vary??.3;let s=1
      switch(t.pattern){
        case'blocks':s=blocks(u,v,w,h,d,vy)*fine;break
        case'planks':{const q=t.across?v:u,o=t.across?u:v,b=t.w||.24,i=Math.floor(q/b),f=q/b-i;s=(f<.12?d:1)*(1-vy/2+vy*hash(i,3))*(.85+.3*noise(q*12,o*1.4));break}
        case'tiles':{const l=(v/h%1+1)%1,q=Math.abs((u/w%1+1)%1-.5)*2;s=(.62+.45*l)*(.62+.5*(1-q))*(1-vy/2+vy*hash(Math.floor(u/w),Math.floor(v/h)));break}
        case'thatch':{const l=(v/(t.h||.7)%1+1)%1;s=(.6+.5*l)*(.65+.7*noise(u*14,v*2.2));break}
        case'frame':{const b=t.w||1.3,e=t.h||1.45,pu=((u%b)+b)%b,pv=((v%e)+e)%e,bar=.16,i=Math.floor(u/b),j=Math.floor(v/e),q=hash(i,j,4),di=q<.3?Math.abs(pu/b-pv/e)*b:q<.6?Math.abs(1-pu/b-pv/e)*b:9;if(ny<.5&&(pu<bar||pv<bar||di<.11)){const k=t.beam||[.23,.155,.105];set(k[0],k[1],k[2],.8+.4*noise(u*9,v*9));A.e=0;return}s=.9+.2*noise(u*3,v*3);break}
        case'paper':{const b=t.w||.42,e=t.h||.5;if(((u%b)+b)%b<.05||((v%e)+e)%e<.05){set(.2,.14,.1);return}break}
        case'cloth':s=.75+.35*Math.sin(u*(t.w||9)+noise(v*2,1)*2);break
        case'speckle':s=.7+.6*noise(u*9,v*9);break
        default:s=.88+.24*noise(u*2.4,v*2.4)}
      set(c[0],c[1],c[2],s*(t.glow?1:.9+.12*(age-.95)*2));if(t.glow)A.e=t.glow}}
  if(p.tint){A.r*=p.tint[0];A.g*=p.tint[1];A.b*=p.tint[2]}}
