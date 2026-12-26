// What has no straight sides: solids that flow into one another, are hollowed, twisted, bent, or drawn along a line; and land that rises and falls.
// Such a solid is a distance: how far is it from here to its surface. It is taken apart into small boxes ("bricks"), each knowing only the few
// pieces near it, so that everything that asks about solids (the picture, the shadow, walking, looking into a room) asks a brick like any other.
// gpu/eye.hlsl says the same distances; change both together.
import {TAU,clamp,mix,hash,finish} from './solid.mjs'
export const smin=(a,b,k)=>{if(!(k>0))return Math.min(a,b);const h=clamp(.5+.5*(b-a)/k,0,1);return b+(a-b)*h-k*h*(1-h)},smax=(a,b,k)=>-smin(-a,-b,k)
const smooth=t=>{t=clamp(t,0,1);return t*t*(3-2*t)}
// ---- one piece. t: 0 flat sides, 1 round or many-sided, 2 ball or dome, 3 a stretch of a tube
export function piece(b,x,y,z){const M=b.M,a=x-b.o[0],c=y-b.o[1],e=z-b.o[2];x=M[0]*a+M[1]*c+M[2]*e;y=M[3]*a+M[4]*c+M[5]*e;z=M[6]*a+M[7]*c+M[8]*e
  if(b.bend){const s=Math.sign(b.bend),R=1/Math.abs(b.bend),X=R-x*s;x=(R-Math.hypot(X,y))*s;y=Math.atan2(y,X)*R}
  if(b.twist){const w=-b.twist*y,C=Math.cos(w),S=Math.sin(w),X=x*C+z*S;z=z*C-x*S;x=X}
  let d;if(b.t===0){d=-1e9;for(let i=0;i<b.pl.length;i+=4){const q=b.pl[i]*x+b.pl[i+1]*y+b.pl[i+2]*z-b.pl[i+3];d=i?smax(d,q,b.round):q}}
  else if(b.t===1){let l=Math.hypot(x,z);if(b.sides){const g=TAU/b.sides,w=Math.atan2(x,z)/g;l*=Math.cos((w-Math.floor(w)-.5)*g)}const k=(b.r1-b.r0)/b.h;d=smax(smax((l-b.r0-k*y)/Math.sqrt(1+k*k),y-b.h,b.round),-y,b.round)}
  else if(b.t===2){const X=x/b.r0,Y=y/b.h,Z=z/b.r1,k=Math.hypot(X,Y,Z),q=Math.hypot(X/b.r0,Y/b.h,Z/b.r1);d=q>1e-6?k*(k-1)/q:-Math.min(b.r0,b.h,b.r1);if(b.half)d=smax(d,-y,b.round)}
  else{const l=Math.hypot(x,z/b.flat),k=-b.B*l+b.A*y;d=k<0?Math.hypot(l,y)-b.r0:k>b.A*b.h?Math.hypot(l,y-b.h)-b.r1:l*b.A+y*b.B-b.r0}
  return d*b.sure}
const {sin,cos}=Math,noise3=(x,y,z)=>{const a=x+1.3*sin(z*1.31+.4),b=y+1.3*sin(x*1.31+2.1),c=z+1.3*sin(y*1.31+4.4);return(sin(a*2.03)*cos(b*1.71+1.1)+sin(b*2.03)*cos(c*1.71+3.2)+sin(c*2.03)*cos(a*1.71+.3))*.5}
// all the pieces of a brick together; whose surface it is stays in `whose`
export let whose=null
export function field(L,x,y,z,r){let d=1e9,e=1e9,q=null,w=null;for(let i=0;i<L.length;i++){const b=L[i],t=piece(b,x,y,z);if(t<e){e=t;q=b}if(L[i+1]?.g===b.g)continue
    if(b.cut){if(-e>d&&q.m)w=q;d=smax(d,-e,b.k)}else{if(e<d)w=q;d=d>1e8?e:smin(d,e,b.k)}e=1e9}
  whose=w;if(r?.a){if(d>2*r.a)d-=r.a;else if(d<-2*r.a)d+=r.a;else d+=r.a*(noise3(x/r.s,y/r.s,z/r.s)*.65+noise3(x*2.3/r.s+7,y*2.3/r.s,z*2.3/r.s)*.35);d*=r.sure}return d}
// ---- taking a melted solid apart
export function bricks(p,low=0){const out=[],K=Math.max(...p.bits.map(b=>b.k)),a=p.rough?.a||0,I=p.lb,base={k:3,src:p.src,one:p.one,ox:p.ox,oy:p.oy,oz:p.oz,M:p.M,g:p.g,m:p.m,m2:null,floor:p.floor,soft:p.soft,rough:p.rough,tilt:0,holes:null},leaf=Math.max(1,Math.cbrt((I[3]-I[0])*(I[4]-I[1])*(I[5]-I[2]))/34),n=Math.max(0,Math.ceil(Math.log2(Math.max(I[3]-I[0],I[4]-I[1],I[5]-I[2])/leaf))),big=leaf*2**n
  const add=(x,y,z,s,list,full)=>{const q={...base,list,full,lb:[Math.max(x,I[0]),Math.max(y,I[1]),Math.max(z,I[2]),Math.min(x+s,I[3]),Math.min(y+s,I[4]),Math.min(z+s,I[5])]};finish(q);if(q.bb[4]>low-.05&&q.lb[3]>q.lb[0]&&q.lb[4]>q.lb[1]&&q.lb[5]>q.lb[2])out.push(q)}
  const go=(x,y,z,s,list)=>{if(x>=I[3]||y>=I[4]||z>=I[5])return;const r=s*.8661,h=s/2,L=list.filter(b=>{const e=r*(b.t===2?1.3:1);return piece(b,x+h,y+h,z+h)-e<=K*1.1+a+.02});if(!L.some(b=>!b.cut))return
    const d=field(L,x+h,y+h,z+h);if(d>r*1.15+a)return;if(d<-r*1.15-a)return add(x,y,z,s,L.slice(0,1),true);if(s<=leaf*1.01||s<=leaf*2.02&&L.length<3||s<=leaf*4.04&&L.length<2)return add(x,y,z,s,L,false);for(let i=0;i<8;i++)go(x+(i&1?h:0),y+(i&2?h:0),z+(i&4?h:0),h,L)}
  go(I[0],I[1],I[2],big,p.bits);return out}
const local=(p,X,Y,Z)=>{const M=p.M,a=X-p.ox,b=Y-p.oy,c=Z-p.oz;return[M[0]*a+M[1]*b+M[2]*c,M[3]*a+M[4]*b+M[5]*c,M[6]*a+M[7]*b+M[8]*c]}
export function inBrick(p,X,Y,Z,e){const[x,y,z]=local(p,X,Y,Z),b=p.lb;return x>=b[0]-e&&x<=b[3]+e&&y>=b[1]-e&&y<=b[4]+e&&z>=b[2]-e&&z<=b[5]+e&&(p.full||field(p.list,x,y,z,p.rough)<e*(p.rough?.sure||1))}
// the height of the surface in one column of such a box; up: how fast one comes away from it going up
export function tops(p,put){if(p.full)return;const M=p.M,b=p.lb,a=p.rough?.a||0,K=Math.max(...p.list.map(q=>q.k)),kk=p.rough?.sure||1
  const go=(x0,y0,z0,x1,y1,z1,L)=>{const u=x1-x0,v=y1-y0,w=z1-z0,x=(x0+x1)/2,y=(y0+y1)/2,z=(z0+z1)/2,r=Math.hypot(u,v,w)/2,N=L.length>1?L.filter(q=>piece(q,x,y,z)-r*(q.t===2?1.3:1)<=K*1.1+a+.02):L;if(!N.some(q=>!q.cut))return;const d=field(N,x,y,z,null);if(Math.abs(d)>r*1.15+a)return
    if(Math.max(u,v,w)>.6){const n=[u,v,w].map(s=>s>.6?2:1);for(let i=0;i<n[0];i++)for(let j=0;j<n[1];j++)for(let k=0;k<n[2];k++)go(x0+u*i/n[0],y0+v*j/n[1],z0+w*k/n[2],x0+u*(i+1)/n[0],y0+v*(j+1)/n[1],z0+w*(k+1)/n[2],N);return}
    // looked at from above: a thin floor has its underside in the same box
    let h=y1,q=field(N,x,h,z);if(q<0)h=y;else for(let i=0;i<4&&q>.03&&h>y0;i++){h=Math.max(y0,h-q);q=field(N,x,h,z)}
    const e=.07,g=[field(N,x+e,h,z)-field(N,x-e,h,z),field(N,x,h+e,z)-field(N,x,h-e,z),field(N,x,h,z+e)-field(N,x,h,z-e)];if(g[1]<.6*Math.hypot(...g))return;put(N,Math.max(.3,g[1]/(2*e)),x0,y0,z0,x1,y1,z1)}
  go(...b,p.list)}
export function stands(p,X,Z,box){const[x,,z]=local(p,X,p.oy,Z),b=box.lb;if(x<b[0]||x>=b[3]||z<b[2]||z>=b[5])return null;let y=b[4],d=1;for(let i=0;i<5&&Math.abs(d)>.015;i++){d=field(box.list,x,y,z,p.rough);y-=d/box.up;if(y<b[1]-.3||y>b[4]+.3)return null}return Math.abs(d)<.05&&y>=b[1]&&y<b[4]?p.oy+y:null}
// how far from it, for asking a whole column at once; ripples of a hand's breadth are left out
export const away=(p,X,Y,Z)=>{const[x,y,z]=local(p,X,Y,Z),b=p.lb;if(x<b[0]-.07||x>b[3]+.07||z<b[2]-.07||z>b[5]+.07)return 9;if(y<b[1]-.07||y>b[4]+.07)return .1;return p.full?-1:field(p.list,x,y,z,p.rough?.a>.15?p.rough:null)}
// a ray through a brick or a stretch of land, in its own frame; below `cut` only
export function strike(p,x,y,z,dx,dy,dz,cut){const b=p.lb,o=[x,y,z],d=[dx,dy,dz],top=Math.min(b[4],cut);let t0=-1e9,t1=1e9;for(let k=0;k<3;k++){const lo=b[k],hi=k===1?top:b[k+3];if(hi<=lo)return 1e9;if(Math.abs(d[k])<1e-9){if(o[k]<lo||o[k]>hi)return 1e9;continue}const u=(lo-o[k])/d[k],v=(hi-o[k])/d[k];t0=Math.max(t0,Math.min(u,v));t1=Math.min(t1,Math.max(u,v))}if(t0>=t1)return 1e9;if(p.full)return t0
  const run=Math.abs(dy)+(p.slope||0)*Math.hypot(dx,dz),f=p.k===4?t=>(y+dy*t-heightAt(x+dx*t,z+dz*t))/run:t=>field(p.list,x+dx*t,y+dy*t,z+dz*t,p.rough);let t=t0;for(let i=0;i<64&&t<t1;i++){const q=f(t);if(q<.01)return t;t+=Math.max(.01,q*.95)}return 1e9}
// ---- the land: heights every half metre over the whole square; a land of many kilometres is measured in wider steps. q: how many to a metre
export const land={n:0,h:null,from:0,low:0,top:0,q:2,N:0,at:null},fine=size=>{let q=2;for(let s=Math.max(...size);s>2400&&q>.25;s/=2)q/=2;return q}
export function heightAt(x,z){const{n,h,from,q,N,at}=land;if(!h)return 0;const a=clamp((x-from)*q,0,n-1.001),b=clamp((z-from)*q,0,n-1.001),i=a|0,j=b|0,u=a-i,v=b-j,w=at[(j>>3)*N+(i>>3)];if(!w)return 0;const k=(Math.abs(w)-1)*81+(j&7)*9+(i&7);return mix(mix(h[k],h[k+1],u),mix(h[k+9],h[k+10],u),v)}
export const onLand=(p,X,Y,Z,e)=>{const b=p.lb;return X>=b[0]-e&&X<=b[3]+e&&Z>=b[2]-e&&Z<=b[5]+e&&Y<heightAt(X,Z)+e}
// the land as it was written (engine/build.mjs) laid over the square that is computed; past the edge of the map it runs out to level ground.
// Where a world has several regions (engine/blocks.mjs) each brings its own: D.list, each {at: the middle of the region, …}
export function spread(D,B){const Q=land.q=D.q||2,m=8,E=m/Q,n=B*2*Q+1,N=2*B/E,L=(D.list||[{...D,at:[0,0]}]).map(d=>{const q=d.q||2,o={at:d.at,cliff:d.cliff,q,w:d.w,hw:(d.w-1)/2/q,hl:(d.d-1)/2/q,G:null};if(d.h){const raw=Uint8Array.from(Buffer.from(d.h,'base64')).buffer;o.G=d.tall?new Float32Array(raw):new Int16Array(raw)}return o}),off=(l,x,z)=>Math.max(Math.abs(x-l.at[0])-l.hw,Math.abs(z-l.at[1])-l.hl,0),near=(L,x,z)=>{let b=L[0],e=1e9;for(const l of L){const v=off(l,x,z);if(v<e){e=v;b=l}}return[b,e]}
  Object.assign(land,{n,N,from:-B,low:0,top:0,at:new Int32Array(N*N)});let h=new Float32Array(81*256),used=0;const box=[],one=new Float32Array(81)
  for(let c=0,t=0;c<N;c++)for(let r=0;r<N;r++,t++){const x0=r*E-B,z0=c*E-B,M=L.filter(l=>Math.max(Math.abs(x0+E/2-l.at[0])-l.hw,Math.abs(z0+E/2-l.at[1])-l.hl)-E/2<6.5);if(!M.some(l=>l.G))continue
    let some=false,lo=1e9,hi=-1e9;for(let j=0,k=0;j<=m;j++)for(let i=0;i<=m;i++,k++){const x=(r*m+i)/Q-B,z=(c*m+j)/Q-B;let l=M[0],e=0;if(M.length>1)[l,e]=near(M,x,z);else e=Math.max(0,off(l,x,z));const{q,hw,hl}=l,v=l.G?l.G[Math.round((clamp(z-l.at[1],-hl,hl)+hl)*q)*l.w+Math.round((clamp(x-l.at[0],-hw,hw)+hw)*q)]/200*(e?1-smooth(e/6.5):1):0;one[k]=v;if(v)some=true;if(v<land.low)land.low=v;if(v>land.top)land.top=v;const f=one[k];if(f<lo)lo=f;if(f>hi)hi=f}
    if(!some)continue;if((used+1)*81>h.length){const g=new Float32Array(h.length*2);g.set(h);h=g}h.set(one,used++*81);const has=!(hi-lo<.011&&Math.abs(hi)<.006);land.at[t]=has?used:-used;box.push(lo-.3,hi+.01)}
  land.h=h=h.slice(0,used*81)
  // which squares of E metres rise or fall, and how deep and how high; their solids are made when they are wanted: patch(x,z) of the corner of one
  const has=t=>land.at[t]>0,boxOf=t=>{const k=(land.at[t]-1)*2;return[box[k],box[k+1]]},lie=L.filter(l=>l.G)
  const patch=(x,z)=>{const t=(z+B)/E*N+(x+B)/E,[lo,hi]=boxOf(t),a=(land.at[t]-1)*81;let run=0;for(let j=0;j<=m;j++)for(let i=0;i<m;i++){const q=a+j*9+i,s=a+i*9+j;run=Math.max(run,Math.abs(h[q+1]-h[q]),Math.abs(h[s+9]-h[s]))}const p={k:4,slope:run*Q*1.42+.02,ox:0,oy:0,oz:0,M:[1,0,0,0,1,0,0,0,1],g:0,m:near(lie,x+E/2,z+E/2)[0].cliff||'rock',m2:null,floor:false,tilt:0,holes:null,lb:[x,lo,z,x+E,hi,z+E]};finish(p);return p}
  return{E,N,has,boxOf,patch}}
// ---- shaping the land: hills and valleys, then roads that lie level from side to side, then the ground of the houses
export function shape(size,hills,roads,met){const Q=fine(size),w=size[0]*Q+1,d=size[1]*Q+1,h=new Float32Array(w*d),X=i=>i/Q-size[0]/2,Z=j=>j/Q-size[1]/2,ns=(x,z)=>{const i=Math.floor(x),j=Math.floor(z);return mix(mix(hash(i,j,31),hash(i+1,j,31),smooth(x-i)),mix(hash(i,j+1,31),hash(i+1,j+1,31),smooth(x-i)),smooth(z-j))*2-1}
  const rise=(x,z,hills)=>{let up=0,dn=0;for(const q of hills){let t,H=q.h;if(q.P){t=1e9;for(let i=1;i<q.P.length;i++){const[a,b,c]=q.P[i-1],[e,f,g]=q.P[i],l=(e-a)**2+(f-b)**2||1,s=clamp(((x-a)*(e-a)+(z-b)*(f-b))/l,0,1),u=Math.hypot(x-a-(e-a)*s,z-b-(f-b)*s)/q.r;if(u<t){t=u;H=mix(c,g,s)}}}else{const a=x-q.x,b=z-q.z;t=Math.hypot((a*q.C-b*q.S)/q.rx,(a*q.S+b*q.C)/q.rz)}
      if(t>1.6)continue;const r=q.rough;if(r)t+=r*.22*(ns(x/9+3,z/9)+ns(x/3.7,z/3.7+9)*.45);const e=Math.max(.06,1-q.steep*.94);let v=H*(1-smooth((t-1+e)/e));if(r)v+=v*r*.16*(ns(x/6,z/6)+ns(x/2.3,z/2.3)*.4);if(q.step){const s=Math.abs(v)/q.step,f=Math.floor(s);v=Math.sign(v)*q.step*(f+smooth((s-f-.72)/.28))}
      if(v>0)up=up?smax(up,v,1.5):v;else if(v<0)dn=dn?smin(dn,v,1.5):v}return up+dn}
  // square by square, asking only the hills that reach it
  const wide=hills.map(q=>{const r=1.61*(q.P?q.r:Math.max(q.rx,q.rz)),P=q.P||[[q.x,q.z]];return[Math.min(...P.map(p=>p[0]))-r,Math.min(...P.map(p=>p[1]))-r,Math.max(...P.map(p=>p[0]))+r,Math.max(...P.map(p=>p[1]))+r]}),N=32
  for(let b=0;b<d;b+=N)for(let a=0;a<w;a+=N){const e=Math.min(w,a+N),f=Math.min(d,b+N),L=hills.filter((q,i)=>wide[i][0]<=X(e)&&wide[i][2]>=X(a)&&wide[i][1]<=Z(f)&&wide[i][3]>=Z(b));if(L.length)for(let j=b;j<f;j++)for(let i=a;i<e;i++)h[j*w+i]=rise(X(i),Z(j),L)}
  const L={w,d,h,q:Q,at(x,z){const a=clamp((x+size[0]/2)*Q,0,w-1.001),b=clamp((z+size[1]/2)*Q,0,d-1.001),i=a|0,j=b|0,u=a-i,v=b-j,k=j*w+i;return mix(mix(h[k],h[k+1],u),mix(h[k+w],h[k+w+1],u),v)}}
  // met: here a region is brought to the heights of its neighbours (engine/border.mjs); the roads come after it, for they are to lie level there too
  met?.(L)
  // roads and rivers take the height of their own middle, evened out along the way; still water is level all over
  const near=new Float32Array(w*d).fill(1e9),to=new Float32Array(w*d),lay=(x,z,r,y,soft)=>{const e=r+soft;for(let j=Math.max(0,Math.floor((z-e+size[1]/2)*Q));j<=Math.min(d-1,(z+e+size[1]/2)*Q);j++)for(let i=Math.max(0,Math.floor((x-e+size[0]/2)*Q));i<=Math.min(w-1,(x+e+size[0]/2)*Q);i++){const q=(Math.hypot(X(i)-x,Z(j)-z)-r)/soft,k=j*w+i;if(q<1&&q<near[k]){near[k]=q;to[k]=y}}}
  for(const q of roads){if(q.P){const y=q.P.map(p=>L.at(...p)),n=q.P.length;for(let i=0;i<n;i++){let s=0,c=0;for(let k=-8;k<=8;k++){const v=y[i+k];if(v===undefined)continue;const e=9-Math.abs(k);s+=v*e;c+=e}q.P[i].y=s/c}}else{let y=1e9;for(let k=0;k<48;k++)y=Math.min(y,L.at(q.x+Math.cos(k/48*TAU)*q.rx,q.z+Math.sin(k/48*TAU)*q.rz));q.y=y}}
  for(const q of roads)if(q.P)for(const p of q.P)lay(p[0],p[1],q.r,p.y,3);else{const g=1+4/Math.min(q.rx,q.rz),a=q.rx*g+1,b=q.rz*g+1;for(let j=Math.max(0,Math.floor((q.z-b+size[1]/2)*Q));j<=Math.min(d-1,(q.z+b+size[1]/2)*Q);j++)for(let i=Math.max(0,Math.floor((q.x-a+size[0]/2)*Q));i<=Math.min(w-1,(q.x+a+size[0]/2)*Q);i++){const t=(Math.hypot((X(i)-q.x)/q.rx,(Z(j)-q.z)/q.rz)-1)*Math.min(q.rx,q.rz)/4,k=j*w+i;if(t<1&&t<near[k]){near[k]=t;to[k]=q.y}}}
  for(let k=0;k<h.length;k++)if(near[k]<1)h[k]=mix(to[k],h[k],smooth(near[k]))
  return L}
// the ground under rooms is made level: r a room in the world, y the height it was written on
export function level(L,size,rooms){const{w,d,h,q:Q}=L,sum=new Float32Array(w*d),all=new Float32Array(w*d),best=new Float32Array(w*d);for(const{r,y}of rooms){const e=6,R=Math.hypot(r.hw,r.hd)+e+1;for(let j=Math.max(0,Math.floor((r.z-R+size[1]/2)*Q));j<=Math.min(d-1,(r.z+R+size[1]/2)*Q);j++)for(let i=Math.max(0,Math.floor((r.x-R+size[0]/2)*Q));i<=Math.min(w-1,(r.x+R+size[0]/2)*Q);i++){const a=i/Q-size[0]/2-r.x,b=j/Q-size[1]/2-r.z,u=Math.abs(a*r.C-b*r.S)-r.hw-1.6,v=Math.abs(a*r.S+b*r.C)-r.hd-1.6,q=Math.hypot(Math.max(u,0),Math.max(v,0)),k=j*w+i,s=Math.min(e,1.5+Math.abs(h[k]-y)*1.3),f=1-smooth(q/s);if(f<=0)continue;const g=f**4;sum[k]+=g*y;all[k]+=g;if(f>best[k])best[k]=f}}
  for(let k=0;k<h.length;k++)if(all[k])h[k]=mix(h[k],sum[k]/all[k],best[k])}
// half centimetres; mountains that need more than sixteen bits are written whole. sea: see openAt
export const pack=(L,cliff,sea)=>{const tall=L.h.some(v=>Math.abs(v)>160);return{w:L.w,d:L.d,cliff,...(L.q!==2?{q:L.q}:{}),...(tall?{tall}:{}),...(sea?{sea:1}:{}),h:Buffer.from((tall?Float32Array.from(L.h,v=>v*200):Int16Array.from(L.h,v=>Math.round(v*200))).buffer).toString('base64')}}
// is water open there, as high as the land is? D: the land as it was built (none: nothing rises there). A land that was made to meet its neighbours (sea) has a sea as high as theirs, not a dug one, and beside it
// lie some that are level all over, whose water is as open as ever: it goes by the piece the place lies in, or nearest to
export function openAt(x,z,D){if(!D)return true;let l=D;if(D.list){let e=1e9;for(const q of D.list){const k=2*(q.q||2),v=Math.max(0,Math.abs(x-q.at[0])-(q.w-1)/k,Math.abs(z-q.at[1])-(q.d-1)/k);if(v<e){e=v;l=q}}if(l.flat)return true}return!(heightAt(x,z)>(l.sea?.05:-.3))}
