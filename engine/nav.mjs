// Where one can stand and walk, on every storey: quarter metres, as many floors one above the other as there are. It is worked out square by square
// (sixteen metres), each when somebody first asks about it, so that how large or how high a world is costs nothing until one walks there.
import {prims,within} from './solid.mjs'
import {land,heightAt,stands,tops,away} from './melt.mjs'
import {B,TILE,NT,kindAt,around,attend,squaresOf} from './world.mjs'
const T=TILE*4,E=6,N=T+2*E,NN=N*N,NO=-99,at=(o,i)=>(o+i)/4-B+.125
// what was carried off since it was built, and the houses that were put up (raise): the squares they touch are worked out again
const away_=new Set(),raised=new Map()
const anew=(x0,z0,x1,z1)=>{const f=v=>Math.max(0,Math.min(NT-1,Math.floor((v+B)/TILE)));for(let z=f(z0-2);z<=f(z1+2);z++)for(let x=f(x0-2);x<=f(x1+2);x++)known.delete(z*NT+x)}
export const without=(ids,on)=>{if(!ids.length)return;const b=[1e9,1e9,-1e9,-1e9];for(const i of ids){on?away_.add(i):away_.delete(i);const q=prims[i].bb;b[0]=Math.min(b[0],q[0]);b[1]=Math.min(b[1],q[2]);b[2]=Math.max(b[2],q[3]);b[3]=Math.max(b[3],q[5])}anew(...b)}
// a house of four walls with a door in the middle of its front: {x,z,y, turn (degrees), w wide, d deep, fits: [{k, at:[across, to the front], w, d}]}; null takes it away
export const raise=(id,o)=>{const was=raised.get(id);if(was&&o&&JSON.stringify(was)===JSON.stringify(o))return;for(const q of[was,o])if(q){const r=Math.hypot(q.w,q.d)/2+.5;if(q===o)raised.set(id,o);else raised.delete(id);anew(q.x-r,q.z-r,q.x+r,q.z+r)}}
export const FLOOR=.18,WALL=.14
function stand(o,tx,tz,t){const a=o.turn*Math.PI/180,c=Math.cos(a),s=Math.sin(a),W=o.w/2,D=o.d/2,r=Math.hypot(W,D)+1,X0=tx*TILE-B,Z0=tz*TILE-B;if(o.x+r<X0||o.x-r>X0+TILE||o.z+r<Z0||o.z-r>Z0+TILE)return
  for(let j=0;j<T;j++)for(let i=0;i<T;i++){const x=X0+i/4+.125-o.x,z=Z0+j/4+.125-o.z,u=x*c-z*s,v=x*s+z*c;if(Math.abs(u)>W+.2||Math.abs(v)>D+.2)continue;const q=j*T+i,at=Math.abs(u)<.45&&v>0,inn=Math.abs(u)<=W&&Math.abs(v)<=D,wall=!at&&(W-Math.abs(u)<WALL+.2||D-Math.abs(v)<WALL+.2)||o.fits?.some(f=>f.d&&Math.abs(u-f.at[0])<f.w/2+.18&&Math.abs(v-f.at[1])<f.d/2+.18)
    let on=false;for(let l=0;l<t.lay.length;l++){const h=t.lay[l][q];if(h===NO||Math.abs(h-o.y)>1.1)continue;on=true;if(inn){t.lay[l][q]=o.y+FLOOR;if(!wall)t.bad[l][q]=0}if(wall)t.bad[l][q]=1}if(inn&&!on){t.lay[0][q]=o.y+FLOOR;t.bad[0][q]=wall?1:0}}}
let occ=new Uint8Array(0),need=new Uint8Array(0);const foot=new Int32Array(NN),upTo=new Int32Array(NN),wet=new Uint8Array(NN),top=new Int32Array(NN)
// one square, worked out with a margin of six steps so that it agrees with the ones beside it
function make(tx,tz){const ox=tx*T-E,oz=tz*T-E,lay=[new Float32Array(NN)],rise=!!land.h,own=around(ox/4-B,oz/4-B,(ox+N)/4-B,(oz+N)/4-B).filter(i=>!away_.has(i)).map(i=>prims[i])
  const span=(p,f)=>{const b=p.bb,z1=Math.min(oz+N-1,(b[5]+B)*4),x0=Math.max(ox,Math.floor((b[0]+B)*4)),x1=Math.min(ox+N-1,(b[3]+B)*4);for(let z=Math.max(oz,Math.floor((b[2]+B)*4));z<=z1;z++)for(let x=x0;x<=x1;x++)f((z-oz)*N+x-ox,x/4-B+.125,z/4-B+.125)}
  let low=1e9;for(let z=0;z<N;z++)for(let x=0;x<N;x++){const i=z*N+x,X=at(ox,x),Z=at(oz,z),y=rise?heightAt(X,Z):0;lay[0][i]=(wet[i]=kindAt(X,Z)==='~'?1:0)?NO:y
    // columns are counted from a little under the land there, so that a mountain needs no more of them than a plain
    foot[i]=rise?Math.floor(Math.min(0,y)*4)+Math.max(0,Math.floor(y*4)-4):0;if(y<low)low=y}
  const more=()=>{const l=new Float32Array(NN).fill(NO);lay.push(l);return l},none=h=>h===NO
  const rest=(i,y)=>{for(let l=0;l<lay.length;l++){const h=lay[l][i];if(none(h)||Math.abs(h-y)<.5){lay[l][i]=none(h)?y:Math.max(h,y);return}}more()[i]=y}
  {const L=[];for(const p of own)if(p.floor&&p.k===3)tops(p,(list,up,...lb)=>{const q={list,up,lb,bb:[0,0,0,0,0,0]},M=p.M,c=[(lb[0]+lb[3])/2,(lb[1]+lb[4])/2,(lb[2]+lb[5])/2],e=[(lb[3]-lb[0])/2,(lb[4]-lb[1])/2,(lb[5]-lb[2])/2],o=[p.ox,p.oy,p.oz];for(let k=0;k<3;k++){const v=o[k]+M[k]*c[0]+M[3+k]*c[1]+M[6+k]*c[2],r=Math.abs(M[k])*e[0]+Math.abs(M[3+k])*e[1]+Math.abs(M[6+k])*e[2];q.bb[k]=v-r;q.bb[k+3]=v+r}span(q,(i,x,z)=>{const y=stands(p,x,z,q);if(y!==null)L.push([i,y])})})
    L.sort((a,b)=>a[1]-b[1]);for(const[i,y]of L)rest(i,y)}
  for(const p of own.filter(p=>p.floor&&p.k!==3).sort((a,b)=>a.bb[4]-b.bb[4]))span(p,(i,x,z)=>{const y=p.bb[4];if(within(p,x,y-.04,z,.02))rest(i,y)})
  // a slit of less than half a metre is stepped over: between a stair and its landing, a quay and a boat
  {const add=[],n0=lay.length;for(let l=0;l<n0;l++)for(let z=3;z<N-3;z++)for(let x=3;x<N-3;x++){const i=z*N+x,h=lay[l][i];if(none(h)||!rise&&h<.05)continue;for(const d of[1,-1,N,-N]){let on=false;for(let k=0;k<n0;k++)if(Math.abs(lay[k][i+d]-h)<.5)on=true;if(on)continue;for(const n of[2,3]){let q=NO;for(let k=0;k<n0;k++){const e=lay[k][i+d*n];if(!none(e)&&Math.abs(e-h)<.35)q=e}if(!none(q)){for(let m=1;m<n;m++)add.push([i+d*m,Math.max(h,q)]);break}}}}
    for(const[i,h]of add){let l=0;for(;l<lay.length;l++){if(!none(lay[l][i])&&Math.abs(lay[l][i]-h)<.5)break;if(none(lay[l][i])){lay[l][i]=h;break}}if(l===lay.length)more()[i]=h}}
  // what is in the way, asked only at the heights somebody standing here or a step beside would fill (the inside of a hill is nobody's business)
  const lowK=h=>Math.ceil((h+.42)*4),topK=h=>Math.floor((h+1.7)*4-.5),bad=lay.map(()=>new Uint8Array(NN));let LV=1;top.fill(-1);for(const l of lay)for(let i=0;i<NN;i++)if(!none(l[i])){const k=topK(l[i]);if(k>top[i])top[i]=k}
  for(let z=1;z<N-1;z++)for(let x=1;x<N-1;x++){const i=z*N+x;if(top[i]<0)continue;for(const q of[i,i-1,i+1,i-N,i+N])LV=Math.max(LV,top[i]-foot[q]+1)}
  const size=NN*LV;if(occ.length<size){occ=new Uint8Array(size);need=new Uint8Array(size)}else{occ.fill(0,0,size);need.fill(0,0,size)}upTo.fill(0)
  for(const l of lay)for(let z=1;z<N-1;z++)for(let x=1;x<N-1;x++){const i=z*N+x,h=l[i];if(none(h))continue;for(const q of[i,i-1,i+1,i-N,i+N]){const a=Math.max(0,lowK(h)-foot[q]),b=Math.min(LV-1,topK(h)-foot[q]);if(b<a)continue;need.fill(1,q*LV+a,q*LV+b+1);if(b+1>upTo[q])upTo[q]=b+1}}
  for(const p of own)if(!p.leaf&&!p.soft&&p.k!==4){const from=Math.floor(p.bb[1]*4),to=Math.floor(p.bb[4]*4);span(p,(i,x,z)=>{const f=foot[i];if(p.k===3){for(let k=Math.max(0,from-f),e=Math.min(to-f,upTo[i]-1);k<=e;){const j=i*LV+k;if(!need[j]||occ[j]){k++;continue}const d=away(p,x,(k+f)/4+.125,z);if(d>5)return;if(d<.07)occ[j]=1;k+=Math.max(1,Math.floor((d-.07)*4))}return}for(let k=Math.max(0,from-f),e=Math.min(to-f,upTo[i]-1);k<=e;k++){const j=i*LV+k;if(need[j]&&!occ[j]&&within(p,x,(k+f)/4+.125,z,.07))occ[j]=1}})}
  const out={lay:[],bad:[]};lay.forEach((g,l)=>{const b=bad[l],G=new Float32Array(T*T),D=new Uint8Array(T*T);for(let z=E;z<N-E;z++)for(let x=E;x<N-E;x++){const i=z*N+x,h=g[i],o=(z-E)*T+x-E;G[o]=h;if(none(h)){D[o]=1;continue}const a=lowK(h),t=topK(h),X=at(ox,x),Z=at(oz,z),y=rise?heightAt(X,Z):0;let s=0;for(const q of[i,i-1,i+1,i-N,i+N])for(let k=Math.max(0,a-foot[q]),e=Math.min(LV-1,t-foot[q]);k<=e&&!s;k++)if(occ[q*LV+k])s=1
      if(l===0&&(rise?Math.abs(h-y)<.02:h===0)&&(wet[i-1]||wet[i+1]||wet[i-N]||wet[i+N]))s=1
      if(rise&&!s&&(h<y-.5||h<y+.05&&Math.hypot(heightAt(X+.25,Z)-heightAt(X-.25,Z),heightAt(X,Z+.25)-heightAt(X,Z-.25))>.55))s=1;D[o]=s}out.lay.push(G);out.bad.push(D)});return out}
const known=new Map(),square=(tx,tz)=>{const k=tz*NT+tx;let t=known.get(k);if(!t){known.set(k,t=make(tx,tz));for(const o of raised.values())stand(o,tx,tz,t)}return t}
// what was worked out of a block that is let go is let go with it
attend({go:({b,k,a,n})=>{if(!k)for(const t of squaresOf(b))known.delete(t);if(away_.size)for(let i=a;i<a+n;i++)away_.delete(i)}})
// one square as it is: the floors one above another and what cannot be stood on (engine/ground.mjs hands them to the world of the residents)
export const squareAt=(tx,tz)=>square(tx,tz)
export const ready=(x,z)=>known.has(Math.floor((z+B)/TILE)*NT+Math.floor((x+B)/TILE)),squares=known
const inside=(x,z)=>Math.abs(x)<B-7&&Math.abs(z)<B-7,where=v=>Math.floor((v+B)*4)
let sq=null,ci=0;const find=(gx,gz)=>{sq=square(gx>>6,gz>>6);ci=(gz&63)*T+(gx&63)}
// the floor under somebody whose feet are at y
export const floorAt=(x,z,y=0)=>{if(!inside(x,z))return y;find(where(x),where(z));const L=sq.lay;let b=NO;for(let l=0;l<L.length;l++){const h=L[l][ci];if(h>b&&h<=y+.5)b=h}if(b===NO)for(let l=0;l<L.length;l++)if(L[l][ci]!==NO)return L[l][ci];return b===NO?0:b}
const layer=y=>{let b=-1,d=.5;const L=sq.lay;for(let l=0;l<L.length;l++){const h=L[l][ci];if(h===NO||sq.bad[l][ci])continue;const e=Math.abs(h-y);if(e<d){d=e;b=l}}return b}
// one short step: the height of the feet after it, or null when something is in the way
export const stepTo=(X,Z,y)=>{if(!inside(X,Z))return null;find(where(X),where(Z));const l=layer(y);return l<0?null:sq.lay[l][ci]}
export const nearFree=(x,z,y,r=3)=>{let best=null,d=r;for(let a=-r;a<=r;a+=.25)for(let b=-r;b<=r;b+=.25){const e=Math.hypot(a,b);if(e<d){const h=stepTo(x+a,z+b,y);if(h!==null){d=e;best=[x+a,h,z+b]}}}return best}
// everything that can be reached on foot from a place, walked out only as far as it takes to answer
function flood(x,y,z){const seen=new Map();let q=[],n=0,count=0;const go=(gx,gz,h)=>{find(gx,gz);const l=layer(h);if(l<0)return;const k=(gz>>6)*NT+(gx>>6);let s=seen.get(k);if(!s)seen.set(k,s=[]);s=s[l]??=new Uint8Array(T*T);if(s[ci])return;s[ci]=1;count++;q.push(gx,gz,sq.lay[l][ci])}
  if(inside(x,z))go(where(x),where(z),y)
  const has=(gx,gz,Y,d)=>{const s=seen.get((gz>>6)*NT+(gx>>6));if(!s)return false;const i=(gz&63)*T+(gx&63),t=square(gx>>6,gz>>6);for(let l=0;l<s.length;l++)if(s[l]?.[i]&&Math.abs(t.lay[l][i]-Y)<d)return true;return false}
  const grow=k=>{for(;k--&&n<q.length;n+=3){const gx=q[n],gz=q[n+1],h=q[n+2];for(const[a,b]of[[gx+1,gz],[gx-1,gz],[gx,gz+1],[gx,gz-1]])if(inside(a/4-B+.125,b/4-B+.125))go(a,b,h)}if(n>3e6){q=q.slice(n);n=0}return n<q.length}
  return{has,grow,size:()=>count}}
// can one walk between here and there? Every place looks for its own way back, straight toward the beginning, and stops where it meets ground already known to be joined to it.
// So a room costs its way to the next known street and no more, and what is shut in is soon walked through
export function reach(x,y,z){const names=new Map(),joined=[0,1],of=()=>{const k=(gz0>>6)*NT+(gx0>>6);let s=names.get(k);if(!s)names.set(k,s=[]);return s};let gx0=0,gz0=0;if(!inside(x,z))return()=>false;const hx=where(x),hz=where(z)
  const visit=(gx,gz,h)=>{gx0=gx;gz0=gz;find(gx,gz);const l=layer(h);return l<0?null:[of()[l]??=new Uint32Array(T*T),ci,sq.lay[l][ci]]}
  {const v=visit(hx,hz,y);if(v)v[0][v[1]]=1}
  const search=(gx,gz,h)=>{const first=visit(gx,gz,h);if(!first)return false;const was=first[0][first[1]];if(was)return joined[was]===1;const id=joined.push(0)-1,K=[],X=[],Z=[],H=[]
    const push=(a,b,h)=>{let i=K.length;const k=Math.hypot(a-hx,b-hz);K.push(k);X.push(a);Z.push(b);H.push(h);while(i){const p=(i-1)>>1;if(K[p]<=k)break;K[i]=K[p];X[i]=X[p];Z[i]=Z[p];H[i]=H[p];i=p}K[i]=k;X[i]=a;Z[i]=b;H[i]=h},pop=()=>{const r=[X[0],Z[0],H[0]],k=K.pop(),a=X.pop(),b=Z.pop(),h=H.pop(),n=K.length;if(n){let i=0;for(;;){let c=2*i+1;if(c>=n)break;if(c+1<n&&K[c+1]<K[c])c++;if(K[c]>=k)break;K[i]=K[c];X[i]=X[c];Z[i]=Z[c];H[i]=H[c];i=c}K[i]=k;X[i]=a;Z[i]=b;H[i]=h}return r}
    first[0][first[1]]=id;push(gx,gz,first[2]);while(K.length){const[gx,gz,h]=pop();for(let d=0;d<4;d++){const a=gx+(d===0)-(d===1),b=gz+(d===2)-(d===3);if(!inside(a/4-B+.125,b/4-B+.125))continue;const v=visit(a,b,h);if(!v)continue;const n=v[0][v[1]];if(n){if(joined[n]===1){joined[id]=1;return true}continue}v[0][v[1]]=id;push(a,b,v[2])}}return false}
  return(X,Y,Z,r=.6)=>{const L=[];for(let a=-r;a<=r;a+=.25)for(let b=-r;b<=r;b+=.25){const gx=where(X+a),gz=where(Z+b);if(gx<0||gz<0||gx>=NT*T||gz>=NT*T)continue;find(gx,gz);for(let l=0;l<sq.lay.length;l++)if(!sq.bad[l][ci]&&Math.abs(sq.lay[l][ci]-Y)<.6)L.push([gx,gz,sq.lay[l][ci]])}return L.some(q=>search(...q))}}
// is somebody here shut in? Not when there is a good stretch to walk, or the way leads to the place asked for
export function shutIn(x,y,z,home,far=6000){const f=flood(x,y,z);while(f.size()<far){const more=f.grow(1000);if(f.has(where(home[0]),where(home[2]),home[1],.6))return false;if(!more)return f.size()<far?f:false}return false}
