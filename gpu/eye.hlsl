// The world drawn by the graphics card, whole, for every picture: solids -> what each ray meets -> its light -> the character of each cell -> the people.
// 32 rays to a character, 4 across and 8 down. Metres; y is up. The data come from engine/eye.mjs, which lays them out exactly as here.
#define TAU 6.28318531
#define FARTHEST 1e8
struct Prim{float3 o;uint k;float3 X;float hw;float3 Y;float hd;float3 Z;float h;float3 lo;int m;float3 hi;int m2;uint hole,holes,g,n;float4 s;float3 c;float folds;float3 tint;float ribs;float leaf,cloth,_1,_2;float4 pl[6];};
struct Hole{float u,v,w,h;float deep;uint k,ax;float side;int m;float _1,_2,_3;};
struct Matter{uint type,flags;float w,h;float3 c;float dark;float3 beam;float vary;float rough,glow;float2 _1;uint4 set[3];};
struct Lamp{float3 p;float r;float3 c;uint glass;};
struct Glyph{uint c;float z[32];float m[32];};
// a piece of something melted together: t 0 flat sides, 1 round, 2 ball, 3 a stretch of a tube; how: 1 cut away, 2 half a ball, 4 a colour of its own, 8 round about its axis
struct Piece{float3 o;uint t;float3 X;float sure;float3 Y;float k;float3 Z;int m;float4 s;uint g,how;float A,B;float3 c;float round;float3 tint;float _1;float twist,bend;uint n;float _2;float4 pl[5];};
struct Limb{float3 a;float h;float3 x;float ra;float3 y;float rb;float3 z;float B;float3 c;float R;float A,sx,sz,s;float k;uint m,g;float n;float fold,ph;float form,deck;};
struct Figure{float3 p;float cy;float sy;uint first,count,hero;int x0,y0,w,h;int X,Y,bx,by;};
struct Cell{float ao;uint ground;uint mat,face;uint n;uint l[8];};
// one way of looking along parallel rays: origin (a0,b0), one ray every s
cbuffer View:register(b0){float3 R;float s;float3 U;float a0;float3 V;float b0;float2 size;float FAR;float reach;int capG;float grew;float2 _v;float4 gap;}
cbuffer Now:register(b1){
  uint cols,rows,lamps,glyphs;int kx,ky;float cw,t;
  float3 sun;float fire;float3 col;float glow;float3 amb;float flick;float3 tint;float turning;
  float3 sr;float SR;float3 su;float SN;float3 sd;float SF;
  float B;uint VN,NT;float Y0;uint mapR,mapC;int gMat;int capM;float2 sunAt;uint2 parts;}
cbuffer One:register(b2){uint who;uint3 _o;}
StructuredBuffer<Prim> P:register(t0);StructuredBuffer<Hole> HO:register(t1);StructuredBuffer<Matter> MT:register(t2);StructuredBuffer<Lamp> LA:register(t3);StructuredBuffer<Glyph> GL:register(t4);
StructuredBuffer<uint> KINDS:register(t5);StructuredBuffer<float4> GR:register(t6);ByteAddressBuffer VOX:register(t7);StructuredBuffer<float> CUT:register(t8);
StructuredBuffer<Limb> LI:register(t9);StructuredBuffer<Figure> FI:register(t10);StructuredBuffer<float4> SKIN:register(t11);
StructuredBuffer<Piece> PI:register(t12);StructuredBuffer<uint> LIST:register(t13);StructuredBuffer<float> LAND:register(t14);StructuredBuffer<uint> ORDER:register(t15); // which solid is drawn when: what is melted, from the front to the back
Texture2D<uint2> SEEN:register(t16);Texture2D<uint2> SHADE:register(t17);StructuredBuffer<Cell> CE:register(t18);StructuredBuffer<float4> FL:register(t19);Texture2D<float> ROUGH:register(t21);Texture2D<uint2> FACE:register(t20); // of what is melted: which way it faces there, and which piece it is
StructuredBuffer<uint> SHEET:register(t24); // the pictures of people and animals (engine/sprite.mjs): a pixel each, red lowest; on top 128: it gives light, 129 to 255: how light it is there
RWStructuredBuffer<uint4> OUT:register(u0);RWStructuredBuffer<Cell> CEW:register(u1);RWStructuredBuffer<float4> FLW:register(u2);
float hash(float3 v){int3 q=int3(v);uint h=uint(q.x)*374761393u^uint(q.y)*668265263u^uint(q.z)*2146483647u;h=(h^(h>>13))*1274126177u;return(h^(h>>16))/4294967296.0;}
float hash(float a,float b){return hash(float3(a,b,0));}
float noise(float2 p){float2 i=floor(p),u=p-i;u=u*u*(3-2*u);return lerp(lerp(hash(i.x,i.y),hash(i.x+1,i.y),u.x),lerp(hash(i.x,i.y+1),hash(i.x+1,i.y+1),u.x),u.y);}
float noise(float x,float y){return noise(float2(x,y));}
// The town's weather and fires (engine/air.mjs), in its own cells: a metre a side, x as here, y = -z, z up.
// WEAR: 0 how many towns tell (0: none), 7 how many fires light them, from 16 the fires (x,y,z, how strong). What a town tells stands from 1, that of the others from where 15 says, sixteen numbers each:
// 0-2 its low corner, 3-5 how many cells, 7 how wet and 8 how snowed on all past them is, 9 where its columns begin (the first's: 64), 10-13 the part of the world it lies in (x0,z0,x1,z1).
// A number a column, in squares of sixteen: how wet, how deep water stands, how much snow, how high its roof or its ground is.
// BURN: 0-2 how many cells (0: nothing burnt), 3-5 the low corner, 6 in how many more towns something burnt, 7 where those begin: eight numbers each, the same, but 6 is where its cells begin; from 8 the first's cells, two numbers each: its three faces' codes (.. 253 charred, 254 burnt through, 255 fallen in), its soot and glow
StructuredBuffer<uint> WEAR:register(t22);StructuredBuffer<uint> BURN:register(t23);
uint2 burnAt(int3 c,uint r,uint at){if(any(c<0)||c.x>=(int)BURN[r]||c.y>=(int)BURN[r+1]||c.z>=(int)BURN[r+2])return 0;uint i=at+2*((c.z*BURN[r+1]+c.y)*BURN[r]+c.x);return uint2(BURN[i],BURN[i+1]);}
float3 inBurn(float3 x,uint r){return float3(x.x,-x.z,x.y)-asfloat(uint3(BURN[r+3],BURN[r+4],BURN[r+5]));}
// the code of the face a surface stands on, and what its cell is like: a surface stands between the middles of two cells, along the way it faces
uint faceAt(float3 x,float3 n,out uint cell){cell=0;if(!BURN[0])return 0;float3 m=abs(float3(n.x,n.z,n.y));int a=m.x>=m.y&&m.x>=m.z?0:m.y>=m.z?1:2;uint b=0;[loop]for(uint k=0;k<=BURN[6];k++){uint r=k?BURN[7]+(k-1)*8:0,at=k?BURN[r+6]:8;float3 g=inBurn(x,r);int3 c=(int3)floor(g),l=c;uint y=burnAt(c,r,at).y;cell=max(cell&255,y&255)|max(cell&65280,y&65280);float f=dot(g-c,float3(a==0,a==1,a==2));if(f<.5)l-=int3(a==0,a==1,a==2);b=max(b,burnAt(l,r,at).x>>(a*8)&255);}return b;}
// how wet, how deep in water, how white with snow it is there; nothing under a roof
uint gridAt(float2 p){uint a=1;[branch]if(WEAR[0]>1){float best=1e9;[loop]for(uint k=0;k<WEAR[0];k++){uint r=k?WEAR[15]+(k-1)*16:1;float4 q=asfloat(uint4(WEAR[r+10],WEAR[r+11],WEAR[r+12],WEAR[r+13]));float d=max(0,max(max(q.x-p.x,p.x-q.z),max(q.y-p.y,p.y-q.w)));if(d<best){best=d;a=r;}}}return a;}
// beyond every town's cells, how wet and how snowed on it is: with several towns their own words run into each other, or the light on the sea would change in a line
float rectAt(float2 p,uint r){float4 q=asfloat(uint4(WEAR[r+10],WEAR[r+11],WEAR[r+12],WEAR[r+13]));return length(max(0,max(q.xy-p,p-q.zw)));}
float3 beyondAt(float2 p,uint a){float2 s=asfloat(uint2(WEAR[a+7],WEAR[a+8]));[branch]if(WEAR[0]>1){float near=1e9,all=0;s=0;uint k;[loop]for(k=0;k<WEAR[0];k++)near=min(near,rectAt(p,k?WEAR[15]+(k-1)*16:1));[loop]for(k=0;k<WEAR[0];k++){uint r=k?WEAR[15]+(k-1)*16:1;float w=(near+8)/(rectAt(p,r)+8);w*=w*w;s+=w*asfloat(uint2(WEAR[r+7],WEAR[r+8]));all+=w;}s/=all;}return float3(s.x,0,s.y);}
float3 wearAt(float3 x,float up){if(!WEAR[0])return 0;uint a=gridAt(x.xz);float2 j=float2(noise(x.xz*1.9),noise(x.zx*2.3+7))-.5;float3 g=float3(x.x+j.x*1.6,-x.z+j.y*1.6,x.y)-asfloat(uint3(WEAR[a],WEAR[a+1],WEAR[a+2]));int2 c=(int2)floor(g.xy);if(any(c<0)||c.x>=(int)WEAR[a+3]||c.y>=(int)WEAR[a+4])return beyondAt(x.xz,a);
  uint t=(uint)(c.y>>4)*((WEAR[a+3]+15)>>4)+(c.x>>4),w=WEAR[WEAR[a+9]+t*256+(c.y&15)*16+(c.x&15)];float top=(w>>24)/255.0*WEAR[a+5];if(g.z<top-1.1-(up<.9?.5:0))return 0;return float3(w&255,w>>8&255,w>>16&255)/255.0;}
float md(float a,float b){return a-b*floor(a/b);}
// ---- what flows together (engine/melt.mjs says the same)
float smin(float a,float b,float k){if(k<=0)return min(a,b);float h=saturate(.5+.5*(b-a)/k);return lerp(b,a,h)-k*h*(1-h);}
float smax(float a,float b,float k){return-smin(-a,-b,k);}
float piece(Piece b,float3 v){v-=b.o;
  // round about its own axis, neither bent nor twisted: how high and how far from the axis says it all
  [branch]if(b.how&8){float y=dot(b.Y,v),l=length(v-b.Y*y),d;[branch]if(b.t==3){float k=-b.B*l+b.A*y;d=k<0?length(float2(l,y))-b.s.x:k>b.A*b.s.z?length(float2(l,y-b.s.z))-b.s.y:l*b.A+y*b.B-b.s.x;}
    else[branch]if(b.t==2){float2 r=b.s.xz,a=float2(l,y)/r;float k=length(a),g=length(a/r);d=g>1e-6?k*(k-1)/g:-min(r.x,r.y);if(b.how&2)d=smax(d,-y,b.round);}
    else{float k=(b.s.y-b.s.x)/b.s.z;d=smax(smax((l-b.s.x-k*y)/sqrt(1+k*k),y-b.s.z,b.round),-y,b.round);}return d*b.sure;}
  float3 q=float3(dot(b.X,v),dot(b.Y,v),dot(b.Z,v));
  [branch]if(b.bend!=0){float r=sign(b.bend),R=1/abs(b.bend),X=R-q.x*r;q.xy=float2((R-length(float2(X,q.y)))*r,atan2(q.y,X)*R);}
  [branch]if(b.twist!=0){float C,S;sincos(-b.twist*q.y,S,C);q.xz=float2(q.x*C+q.z*S,q.z*C-q.x*S);}
  float d;[branch]if(b.t==0){d=dot(b.pl[0].xyz,q)-b.pl[0].w;[loop]for(uint i=1;i<b.n;i++)d=smax(d,dot(b.pl[min(i,4)].xyz,q)-b.pl[min(i,4)].w,b.round);if(b.n==6)d=smax(d,-q.y,b.round);}
  else[branch]if(b.t==1){float l=length(q.xz);[branch]if(b.s.w>0){float g=TAU/b.s.w,w=atan2(q.x,q.z)/g;l*=cos((w-floor(w)-.5)*g);}float k=(b.s.y-b.s.x)/b.s.z;d=smax(smax((l-b.s.x-k*q.y)/sqrt(1+k*k),q.y-b.s.z,b.round),-q.y,b.round);}
  else[branch]if(b.t==2){float3 r=b.s.xzy,a=q/r;float k=length(a),g=length(a/r);d=g>1e-6?k*(k-1)/g:-min(r.x,min(r.y,r.z));if(b.how&2)d=smax(d,-q.y,b.round);}
  else{float l=length(float2(q.x,q.z/b.s.w)),k=-b.B*l+b.A*q.y;d=k<0?length(float2(l,q.y))-b.s.x:k>b.A*b.s.z?length(float2(l,q.y-b.s.z))-b.s.y:l*b.A+q.y*b.B-b.s.x;}
  return d*b.sure;}
float grain(float3 p){p+=1.3*sin(p.zxy*1.31+float3(.4,2.1,4.4));return dot(sin(p*2.03),cos(p.yzx*1.71+float3(1.1,3.2,.3)))*.5;}
// all the pieces of a brick together; whose: the one whose surface it is
float melted(Prim p,float3 q,out int whose){float d=1e9,e=1e9;int a=-1;whose=-1;[loop]for(uint i=0;i<p.holes;i++){uint L=LIST[p.hole+i],j=L&0x7fffffff;Piece b=PI[j];float t=piece(b,q);if(t<e){e=t;a=(int)j;}if(!(L>>31))continue;
    if(b.how&1){if(-e>d&&b.m>=0)whose=a;d=smax(d,-e,b.k);}else{if(e<d)whose=a;d=d>FARTHEST?e:smin(d,e,b.k);}e=1e9;}
  [branch]if(p.s.x>0){float A=p.s.x;[branch]if(abs(d)>2*A)d-=A*sign(d);else d+=A*(grain(q*p.s.y)*.65+grain(q*2.3*p.s.y+float3(7,0,0))*.35);d*=p.s.z;}return d;}
// ---- the land: heights every half metre
float high(float2 p){int n=(int)LAND[0],N=(int)LAND[2];float2 a=clamp((p-LAND[1])*LAND[3],0,n-1.001),i=floor(a),u=a-i;int2 c=(int2)i;int w=abs((int)LAND[4+(c.y>>3)*N+(c.x>>3)]);[branch]if(!w)return 0;int k=4+N*N+(w-1)*81+(c.y&7)*9+(c.x&7);return lerp(lerp(LAND[k],LAND[k+1],u.x),lerp(LAND[k+9],LAND[k+10],u.x),u.y);}
// where a ray meets the level ground; not where the land rises or falls: there it meets the land itself
float level(float3 E,float3 D){float t=-E.y/D.y;if(LAND[3]>0){float2 p=E.xz+D.xz*t;int n=(int)LAND[2];int2 c=(int2)floor((p-LAND[1])*LAND[3]/8);if(c.x>=0&&c.y>=0&&c.x<n&&c.y<n&&LAND[4+c.y*n+c.x]>0)return 1e9;}return t;}
// ---- one ray, one solid
struct Hit{float t;float3 n;int m;int s;};
bool within(Hole q,float u,float v){u=abs(u-q.u);v-=q.v;if(q.k==3)return u*u+v*v<q.w*q.w;float a=q.w/2;if(u>a||v<0||v>q.h)return false;if(q.k==0)return true;
  if(q.k==1){float e=q.h-a;return v<e||u*u+(v-e)*(v-e)<a*a;}
  float r=q.w*1.05,e=q.h-sqrt(r*r-(r-a)*(r-a));return v<e||(u+r-a)*(u+r-a)+(v-e)*(v-e)<r*r;}
int hole(Prim p,float3 q,uint ax){float u=ax?q.z:q.x,n=ax?q.x:q.z,f=ax?p.hw:p.hd;[loop]for(uint i=p.hole;i<p.hole+p.holes;i++){Hole o=HO[i];if(o.ax!=ax||abs(u-o.u)>o.w)continue;if(n*o.side<0)continue;if(f-abs(n)>o.deep)continue;if(within(o,u,q.y))return(int)i;}return-1;}
Hit strike(Prim p,float3 o,float3 d,float cut){Hit H;H.t=1e9;H.n=float3(0,1,0);H.m=-1;H.s=-1;
  if(p.k==0){float a=-1e9,b=1e9;int f=-1;[loop]for(uint i=0;i<=p.n;i++){float4 q=i<p.n?p.pl[min(i,5)]:float4(0,1,0,cut);if(i==p.n&&cut>FARTHEST)break;float e=dot(q.xyz,d),w=q.w-dot(q.xyz,o);if(e<-1e-7){float t=w/e;if(t>a){a=t;f=i;}}else if(e>1e-7){b=min(b,w/e);}else if(w<0)return H;}
    if(a>=b)return H;H.t=a;if(f==(int)p.n){H.m=-2;return H;}H.n=p.pl[clamp(f,0,5)].xyz;
    if(p.holes&&H.n.y<.3){uint ax=abs(H.n.x)>.5?1:0;float3 h=o+d*a;int q=hole(p,h,ax);if(q>=0){float t=a;int last=q;[loop]for(int k=0;k<300;k++){t+=.09;if(t>=b){int m=HO[q].m;if(m>=0){H.m=m;H.s=last;H.t=b;}else H.t=1e9;return H;}
          h=o+d*t;int w=hole(p,h,ax);if(w>=0){last=w;continue;}Hole L=HO[last];float f1=ax?p.hw:p.hd,n=abs(ax?h.x:h.z);H.t=t;H.s=last;if(f1-n>L.deep){H.m=L.m;return H;}
          H.m=-3;float du=(ax?h.z:h.x)-L.u,vv=h.y-L.v;if(vv<.06)H.n=float3(0,1,0);else{H.n.y=vv>L.h*.75?-.5:0;if(ax){H.n.x=0;H.n.z=-sign(du);}else{H.n.z=0;H.n.x=-sign(du);}}return H;}}}
    return H;}
  if(p.k==1){float r0=p.s.x,r1=p.s.y,h=min(p.h,cut),k=(r1-r0)/p.h,rh=r0+k*h;if(d.y<0){float t=(h-o.y)/d.y;float2 q=o.xz+d.xz*t;if(dot(q,q)<rh*rh){if(cut<p.h)H.m=-2;H.t=t;return H;}}
    float r=r0+k*o.y,A=dot(d.xz,d.xz)-k*k*d.y*d.y,Bq=dot(o.xz,d.xz)-r*k*d.y,c=dot(o.xz,o.xz)-r*r,D=Bq*Bq-A*c;if(D<0||abs(A)<1e-9)return H;float q=sqrt(D),best=1e9;[unroll]for(int i=0;i<2;i++){float t=(-Bq+(i?q:-q))/A,y=o.y+d.y*t;if(y<0||y>h||r0+k*y<0)continue;best=min(best,t);}
    if(best>FARTHEST)return H;float2 x=o.xz+d.xz*best;if(p.s.w>0){float g=TAU/p.s.w,an=(floor(atan2(x.x,x.y)/g)+.5)*g;x=float2(sin(an),cos(an));}float w=1/sqrt(1+k*k);x=x/max(length(x),1e-6)*w;H.n=float3(x.x,-k*w,x.y);H.t=best;return H;}
  if(cut<p.s.y)return H;float3 i=1/p.s.xyz,a=o*i,e=d*i;float A=dot(e,e),Bq=dot(a,e),D=Bq*Bq-A*(dot(a,a)-1);if(D<0)return H;float q=sqrt(D);[unroll]for(int j=0;j<2;j++){float t=(-Bq+(j?q:-q))/A;float3 h=o+d*t;if(h.y<p.s.w-1e-5)continue;H.n=normalize(h*i*i);H.t=t;return H;}return H;}
// a ray through one brick, or through one square of the land, below `cut`
// from: nothing is met before that (what the thick rays found)
float walk(Prim p,float3 o,float3 d,float cut,float from){float3 lo=p.lo,hi=float3(p.hi.x,min(p.hi.y,cut),p.hi.z);if(hi.y<=lo.y)return 1e9;d+=float3(abs(d)<1e-7)*1e-7;float3 a=(lo-o)/d,b=(hi-o)/d,m=min(a,b),M=max(a,b);float t=max(m.x,max(m.y,m.z)),e=min(M.x,min(M.y,M.z));t=max(t,from);if(t>=e)return 1e9;if(p.k==3&&p.n)return t;int w;
  if(p.k==4){float was=1e9,at=t,run=1/(abs(d.y)+p.s.x*length(d.xz));[loop]for(int i=0;i<40;i++){float3 x=o+d*t;float q=x.y-high(x.xz);if(q<=0){if(i){float u=at,v=t;[loop]for(int k=0;k<6;k++){float c=(u+v)/2;x=o+d*c;if(x.y<high(x.xz))v=c;else u=c;}t=v;}return t;}if(t>=e)break;at=t;t=min(e,t+max(.05,q*run));}return 1e9;}
  float near=max(.007,s*.4),step=max(.012,s*1.3); // as fine as one point of the picture
  [loop]for(int i=0;i<32&&t<e;i++){float q=melted(p,o+d*t,w);if(q<near)return t;t+=max(step*(1+i*.3),q);}return 1e9;}
// what a ray met at a distance that is known: which way it faces, and what it is
Hit found(Prim p,float3 o,float3 d,float t,float cut){Hit H;H.t=t;H.s=-1;H.m=-1;H.n=float3(0,1,0);float3 x=o+d*t;if(cut<p.hi.y&&x.y>cut-.004){H.m=-2;return H;}
  if(p.k==4){const float e=.9/LAND[3];H.n=normalize(float3(high(x.xz-float2(e,0))-high(x.xz+float2(e,0)),2*e,high(x.xz-float2(0,e))-high(x.xz+float2(0,e))));return H;}
  int w;const float e=.02;float a=melted(p,x+float3(e,-e,-e),w),b=melted(p,x+float3(-e,-e,e),w),c=melted(p,x+float3(-e,e,-e),w),g=melted(p,x+e,w);H.n=normalize(float3(a-b-c+g,-a-b+c+g,-a+b-c+g)+float3(0,1e-6,0));if(melted(p,x,H.s)<-.05){H.m=-2;return H;}if(H.s>=0)H.m=PI[H.s].m;return H;} // well inside where the ray came in: what was before it has been taken away, this is the cut
float3 into(Prim p,float3 v){return float3(dot(p.X,v),dot(p.Y,v),dot(p.Z,v));}
Hit again(Prim p,float3 E,float3 D,float t,float cut,uint2 px){float3 q=E-p.o;[branch]if(p.k==3){uint2 f=FACE.Load(int3(px,0));Hit H;H.t=t;H.n=float3(f16tof32(f.x),0,f16tof32(f.x>>16));H.n.y=sqrt(saturate(1-dot(H.n,H.n)))*(f.y>>31?-1:1);H.s=(int)(f.y&0xffffff)-1;H.m=f.y>>30&1?-2:H.s>=0?PI[H.s].m:-1;return H;}[branch]if(p.k>2)return found(p,into(p,q),into(p,D),t,cut);return strike(p,into(p,q),into(p,D),cut);}
// one thick ray a character: how far all its 32 thin ones can go before anything melted may be near
float thick(Prim p,float3 o,float3 d,float cut,float r){float3 lo=p.lo-r,hi=float3(p.hi.x,min(p.hi.y,cut),p.hi.z)+r;d+=float3(abs(d)<1e-7)*1e-7;float3 a=(lo-o)/d,b=(hi-o)/d,m=min(a,b),M=max(a,b);float t=max(m.x,max(m.y,m.z)),e=min(M.x,min(M.y,M.z)),was=t;if(t>=e)return 1e9;if(p.n)return t;int w;[loop]for(int i=0;i<24&&t<e;i++){float q=melted(p,o+d*t,w)-r;if(q<0)return was;was=t;t+=max(r*.35,q);}return t<e?t:1e9;}
Hit meet(Prim p,float3 E,float3 D,float cut,float from){float3 q=E-p.o;[branch]if(p.k>2){Hit H;H.n=float3(0,1,0);H.m=-1;H.s=-1;H.t=walk(p,into(p,q),into(p,D),cut,from);return H;}return strike(p,float3(dot(p.X,q),dot(p.Y,q),dot(p.Z,q)),float3(dot(p.X,D),dot(p.Y,D),dot(p.Z,D)),cut);}
float cutOf(uint i){return capG<0?1e9:CUT[i];}
// ---- which solid each ray meets: the box of every solid is drawn, and inside it the ray is answered exactly
struct Vert{linear noperspective centroid float4 p:SV_Position;nointerpolation uint i:I;};
Vert corner(uint v,uint i,float r){static const uint C[36]={0,2,1,1,2,3, 4,5,6,5,7,6, 0,1,4,1,5,4, 2,6,3,3,6,7, 0,4,2,2,4,6, 1,3,5,3,7,5};Prim p=P[i];uint c=C[v];float3 q=lerp(p.lo-r,p.hi+r,float3(c&1,c>>1&1,c>>2)),w=p.o+p.X*q.x+p.Y*q.y+p.Z*q.z;Vert o;o.i=i;o.p=float4((dot(R,w)-a0)/s/size.x*2-1,1-(b0-dot(U,w))/s/size.y*2,(dot(V,w)+FAR)/reach,1);if(cutOf(i)<=(p.k>2?p.lo.y:0)||p.k==3&&p.n&&cutOf(i)>=p.hi.y)o.p=float4(9,9,9,1);return o;}
Vert vs(uint v:SV_VertexID,uint at:SV_InstanceID){return corner(v,ORDER[at],0);}
Vert vsThick(uint v:SV_VertexID,uint at:SV_InstanceID){uint i=ORDER[at];if(P[i].k!=3){Vert o;o.i=i;o.p=float4(9,9,9,1);return o;}return corner(v,i,4.5*s);}
struct Rough{float t:SV_Target;float z:SV_DepthGreaterEqual;};
Rough psThick(Vert v){Prim p=P[v.i];float3 q=R*(a0+v.p.x*4*s)+U*(b0-v.p.y*8*s)-V*FAR-p.o;Rough o;o.t=thick(p,into(p,q),into(p,V),cutOf(v.i),4.5*s);if(o.t>FARTHEST)discard;o.z=max(o.t/reach,v.p.z);return o;}
struct Pix{uint2 id:SV_Target0;uint2 face:SV_Target1;float z:SV_DepthGreaterEqual;};
Pix ps(Vert v){Prim p=P[v.i];float3 E=R*(a0+v.p.x*s)+U*(b0-v.p.y*s)-V*FAR;float from=0;if(p.k==3){from=ROUGH.Load(int3(v.p.xy/float2(4,8),0));if(from>FARTHEST)discard;}Hit h=meet(p,E,V,cutOf(v.i),from);if(h.t>FARTHEST)discard;
  // whoever is walked with is hidden: what stands before them opens around them, character by character
  if(gap.z>0&&h.t<gap.w){float2 a=(float2(a0+v.p.x*s,b0-v.p.y*s)-gap.xy)/float2(1.3,1.6);if(length(a)<gap.z*(.72+.4*hash(floor(v.p.x/4),floor(v.p.y/8))))discard;}
  [branch]if(BURN[0]){float3 w=E+V*h.t;uint cell;Hit f=h;if(p.k==3)f=found(p,into(p,E-p.o),into(p,V),h.t,cutOf(v.i));uint b=faceAt(w,p.X*f.n.x+p.Y*f.n.y+p.Z*f.n.z,cell);if(b==255&&p.k!=4||b==254&&MT[max(p.m,0)].flags&16)discard;}
  if(p.leaf>0){float3 w=E+V*h.t,l=w-p.o,q=float3(dot(p.X,l),dot(p.Y,l),dot(p.Z,l));if(hash(q*9)<p.leaf||noise((p.o.x+q.x)*1.9+q.y*1.5,(p.o.z+q.z)*1.9-q.y*1.7)<.34)discard;}
  Pix o;o.face=0;[branch]if(p.k==3){Hit f=found(p,into(p,E-p.o),into(p,V),h.t,cutOf(v.i));o.face=uint2(f32tof16(f.n.x)|f32tof16(f.n.z)<<16,(uint)(f.s+1)|(f.m==-2?1u<<30:0)|(f.n.y<0?1u<<31:0));}
  o.id=uint2(v.i+1,asuint(h.t));o.z=max(h.t/reach,v.p.z);return o;}
// ---- what light can pass, and how much sky a place sees: half metres, solid or not, in squares of 32; what was not looked at yet is empty
bool solid(float3 p){int3 c=int3((p.x+B)*2,(p.y-Y0)*2,(p.z+B)*2);if(p.y<=Y0||p.x<-B||p.z<-B||c.x>=(int)VN||c.z>=(int)VN)return false;uint2 h=VOX.Load2(((uint)(c.z>>5)*NT+(c.x>>5))*8);c.y-=(int)(h.y>>16);h.y&=65535;if(c.y<0||(uint)c.y>=h.y)return false;uint i=((uint)(c.z&31)*32+(c.x&31))*h.y+c.y;return VOX.Load((h.x+(i>>5))<<2)>>(i&31)&1;}
bool seen(float3 a,float3 b){float3 d=b-a;float l=length(d);int n=(int)ceil((l-1)/.45);[loop]for(int i=1;i<n;i++)if(solid(a+d*(i*.45/l)))return false;return true;}
float open(float3 p,float3 n){float q=0,t=0;static const float L[4]={.7,1.5,3,5.5};[loop]for(int i=0;i<16;i++){float y=1-(i+.5)/8.6,r=sqrt(max(0,1-y*y)),w=i*2.39996;float3 d=float3(cos(w)*r,y,sin(w)*r);float a=dot(d,n);if(a<.1)continue;t+=a;[loop]for(int k=0;k<4;k++)if(solid(p+d*L[k])){q+=a*(1-L[k]*.1);break;}}return t>0?1-q/t:1;}
float behind(int2 i){uint2 q=SHADE.Load(int3(i,0));return q.x?asfloat(q.y):1e9;}
float lit(float3 p){float a=(dot(sr,p)-sunAt.x+SN*SR/2)/SR,b=(SN*SR/2-(dot(su,p)-sunAt.y))/SR,t=dot(sd,p)+SF-.14*max(1,SR/.085);if(a<0||b<0||a>SN-2||b>SN-2)return 1;int2 i=int2(a,b);float2 f=float2(a,b)-i;
  float4 q=float4(behind(i),behind(i+int2(1,0)),behind(i+int2(0,1)),behind(i+1));q=q>t?1:0;return lerp(lerp(q.x,q.y,f.x),lerp(q.z,q.w,f.x),f.y);}
// (as in world.mjs: each region wavers by its own metres, and goes over into the one that was there before in its last eight)
float waver(float2 p){float j=0,best=1e9;[branch]if(!parts.x)j=noise(p.x*.35,p.y*.35);else[loop]for(uint k=0;k<parts.x;k++){uint r=parts.y+k*6;float4 q=asfloat(uint4(KINDS[r],KINDS[r+1],KINDS[r+2],KINDS[r+3]));float d=max(0,max(max(q.x-p.x,p.x-q.z),max(q.y-p.y,p.y-q.w)));if(d<best){float2 o=p-asfloat(uint2(KINDS[r+4],KINDS[r+5]));j=lerp(j,noise(o.x*.35,o.y*.35),smoothstep(0,8,best-d));best=d;}}return j;}
uint groundAt(float x,float z){float j=(waver(float2(x,z))-.5)*3.2;int c=(int)floor(x/2+(mapC-1)/2.0+j*.5+.5),r=(int)floor(z/4+(mapR-1)/2.0+j*.25+.5);return KINDS[clamp(r,0,(int)mapR-1)*mapC+clamp(c,0,(int)mapC-1)];}
// ---- what things are made of: colour, and light of its own in w
float blocks(float u,float v,float bw,float bh,float dark,float vary){float r=floor(v/bh),w=u/bw+((int)r&1?.5:0),c=floor(w);return((w-c)*bw<.035||v-r*bh<.035?dark:1)*(1-vary/2+vary*hash(float3(c,r,7)));}
static const float3 JEWEL[6]={float3(1,.16,.12),float3(.14,.3,1),float3(1,.7,.14),float3(.12,.72,.36),float3(.62,.2,.95),float3(.2,.62,1)};
float4 paint(int mm,Prim p,Hit H,float3 q,float3 w){float3 n=H.n,c;float u,v,e=0,k=1;Matter M=MT[mm];
  if(p.k==1){u=atan2(q.x,q.z)*max(p.s.x,p.s.y);v=q.y;if(n.y>.95){u=q.x;v=q.z;}}else if(p.k==2){u=atan2(q.x,q.z)*p.s.x;v=q.y;}else if(p.k>2){if(abs(n.y)>.72){u=q.x;v=q.z;}else{u=abs(n.x)>abs(n.z)?q.z:q.x;v=q.y;}}else if(abs(n.y)>.95){u=q.x;v=q.z;}else{u=abs(n.x)>abs(n.z)?q.z:q.x;v=q.y/sqrt(1-n.y*n.y);}
  float age=.74+.42*noise(w.x*.45+w.y*.2,w.z*.45-w.y*.55),fine=.9+.2*noise(u*7,v*7);
  [branch]switch(M.type){
    case 0:c=float3(.68,.63,.54);k=(n.y>.95?blocks(u,v,1.1,1.1,.6,.22):blocks(u,v,1.05,.52,.5,.34))*age*fine;break;
    case 1:c=float3(.76,.71,.62);k=age*fine;break;
    case 2:c=float3(.87,.84,.77);k=blocks(u,v,1.6,.8,.7,.14)*(abs(noise(u*.9+v*.5,v*1.3)-.5)<.03?.8:1)*(.82+.24*noise(w.x*.3,w.z*.3+w.y*.3));break;
    case 3:{float a=atan2(q.x,q.z)*10/TAU,f=abs(a-floor(a)-.5)*2;c=float3(.88,.85,.78);k=(n.y>.9?1:.5+.55*sqrt(1-f*f))*(.84+.22*noise(w.x,w.y*.6));break;}
    case 4:{float a=md(u,1.3);if(a<.55){c=float3(.85,.82,.75);k=frac(a/.55*3)<.3?.5:1;}else{c=float3(.62,.36,.27);k=.6+.9*noise(u*4.3,v*4.3);}break;}
    case 5:{float a=p.hw*(1-q.y/p.h)-abs(abs(n.x)>.5?q.z:q.x),b=min(a*p.h/sqrt(p.h*p.h+p.hw*p.hw),q.y);if(b<.3)c=float3(.9,.87,.8);else if(b<.42)c=float3(.4,.38,.36);else if(noise(q.x*2.6,q.y*2.2)>.46){c=float3(.86,.82,.74);k=.65+.6*noise(q.x*6,q.y*6);}else c=float3(.2,.29,.4);break;}
    case 6:c=float3(.8,.64,.42);k=blocks(u,v,1.3,.7,.62,.2)*age*fine;break;
    case 7:{c=float3(.82,.65,.42);k=blocks(u,v,2.2,1.5,.6,.12)*age;float a=hash(float3(floor(u*2.6),floor(v*1.9),3)),b=hash(float3(floor(u*7.8),floor(v*5.7),5));if(frac(v/1.5)>.18&&a>.42&&b>.42){float d=hash(float3(floor(u*2.6),floor(v*1.9),9));if(d<.22){c=float3(.62,.26,.16);k=1;}else if(d<.4){c=float3(.2,.38,.46);k=1;}else c*=float3(.52,.5,.48);}break;}
    case 8:c=(int)floor(v/.8)&1?float3(.66,.36,.26):float3(.78,.68,.52);k=blocks(u,v,.8,.4,.62,.22)*fine;break;
    case 9:c=float3(.33,.38,.46);k=blocks(u,v,.42,.34,.5,.5)*(.72+.45*frac(v/.34))*age*1.15;break;
    case 10:c=float3(.70,.37,.24);k=(.62+.45*frac(v/.5))*(.62+.5*(1-abs(frac(u/.34)-.5)*2))*(.8+.35*hash(floor(u/.34),floor(v/.5)));break;
    case 11:c=float3(.36,.60,.53);k=(frac(atan2(q.x,q.z)*(p.ribs>0?p.ribs:16)/TAU)<.12?1.45:.78+.2*noise(u*2,v*2))*age*1.1;break;
    case 12:c=float3(.98,.72,.26);k=.75+.4*noise(u*3,v*3);e=.05;break;
    case 13:{float a=floor(u/.24);c=float3(.50,.385,.27);k=(u/.24-a<.12?.45:1)*(.75+.4*hash(a,0))*(.85+.3*noise(u*12,v*1.4));break;}
    case 14:{float a=floor(u/.28);if(md(v,1.5)<.14)c=float3(.3,.28,.26);else{c=float3(.36,.245,.165);k=(u/.28-a<.14?.4:1)*(.8+.3*hash(a,0));}break;}
    case 15:c=float3(.2,.2,.22);break;
    case 16:if(abs(p.hw-abs(q.x))<.22)c=float3(.85,.62,.24);else{c=float3(.62,.09,.1);k=.85+.3*noise(q.x*8,q.z*8);}break;
    case 17:c=float3(.05,.045,.05);break;
    case 18:c=float3(.52,.48,.42);k=.8*fine;break;
    case 19:c=float3(.2,.18,.17);break;
    case 20:c=float3(1,.8,.45);e=1.6;break;
    case 21:c=float3(1,.86,.55);e=1.2;break;
    case 22:c=p.cloth>0?p.c:float3(.13,.25,.18);k=.55+.9*hash(w*9);break;
    case 23:c=float3(.20,.29,.17);k=.55+.9*hash(w*9);break;
    case 24:c=float3(.36,.28,.21);k=.6+.6*noise(u*9,v*2);break;
    case 25:c=float3(.1,.25,.34);break;
    case 26:{Hole o=HO[max(H.s,0)];float a=(o.ax?q.z:q.x)-o.u,b=q.y-o.v;c=float3(.42,.39,.35);k=.8;
      if(o.k==3){float r=length(float2(a,b))/o.w,t=atan2(b,a),m=r<.38?8:16,f=frac(t*m/TAU);int j=r<.16?0:r<.38?1:r<.68?2:3;if(r>.93||abs(r-.16)<.035||abs(r-.38)<.035||abs(r-.68)<.035||(j&&(f<.11||f>.89)))c=float3(.5,.46,.4);else{c=JEWEL[(uint)(j*2+(int)floor(t*m/TAU)%2+7)%6];k=1;e=1.15;}}
      else{float h=o.w/2;if(!(abs(a)<(o.w>1.3?.07:0)||abs(abs(a)-h)<.07)){float i=floor((a+h)*2.6),j=floor(b*1.9);c=JEWEL[min(5,(uint)floor(hash(float3(i,j,floor(o.u*3+.5)))*6))];k=1;e=.6+.65*hash(float3(i,j,4));}}break;}
    case 27:{Hole o=HO[max(H.s,0)];float a=(o.ax?q.z:q.x)-o.u,b=q.y-o.v;if(abs(a)<.06||md(b,.7)<.09)c=float3(.3,.24,.18);else{c=float3(1,.66,.28);e=.9;}break;}
    case 40:c=p.cloth>0?p.c:.7;k=p.k==1&&p.folds>0?.72+.36*sin(atan2(q.x,q.z)*p.folds+.6):1;break;
    default:{c=M.flags&1?M.c:p.cloth>0?p.c:.7;float g=M.w,h=M.h,d=M.dark,y=M.vary,z=1;bool done=false;
      switch(M.type-50){
        case 1:z=blocks(u,v,g,h,d,y)*fine;break;
        case 2:{float a=M.flags&2?v:u,o=M.flags&2?u:v,i=floor(a/g);z=(a/g-i<.12?d:1)*(1-y/2+y*hash(i,3))*(.85+.3*noise(a*12,o*1.4));break;}
        case 3:z=(.62+.45*frac(v/h))*(.62+.5*(1-abs(frac(u/g)-.5)*2))*(1-y/2+y*hash(floor(u/g),floor(v/h)));break;
        case 4:z=(.6+.5*frac(v/h))*(.65+.7*noise(u*14,v*2.2));break;
        case 5:{float a=md(u,g),b=md(v,h),j=hash(float3(floor(u/g),floor(v/h),4)),di=j<.3?abs(a/g-b/h)*g:j<.6?abs(1-a/g-b/h)*g:9;if(n.y<.5&&(a<.16||b<.16||di<.11)){c=M.beam*(.8+.4*noise(u*9,v*9));done=true;}z=.9+.2*noise(u*3,v*3);break;}
        case 6:if(md(u,g)<.05||md(v,h)<.05){c=float3(.2,.14,.1);done=true;}break;
        case 7:z=.75+.35*sin(u*g+noise(v*2,1)*2);break;
        case 8:z=.7+.6*noise(u*9,v*9);break;
        default:z=.88+.24*noise(u*2.4,v*2.4);break;}
      if(!done){k=z*(M.glow>0?1:.9+.12*(age-.95)*2);e=M.glow;}break;}}
  return float4(c*k*p.tint,e);}
// the lamps that shine on the square of a place: where their numbers begin in LIST, and where they end
uint2 lampsAt(float3 p){int2 c=clamp((int2)floor((p.xz+B)/16),0,(int)NT-1);uint t=(uint)c.y*NT+c.x;return uint2(LIST[t],LIST[t+1]);}
// ---- the middle of each character first: what it is, which lamps reach it, how much sky
[numthreads(8,8,1)]void cells(uint3 id:SV_DispatchThreadID){if(id.x>=cols||id.y>=rows)return;Cell o=(Cell)0;uint2 px=uint2(id.x*4+2,id.y*8+4);
  float3 E=R*(a0+(px.x+.5)*s)+U*(b0-(px.y+.5)*s)-V*FAR;uint2 q=SEEN.Load(int3(px,0));float g=level(E,V),t=q.x?asfloat(q.y):1e9;if(!q.x&&g>FARTHEST)g=-E.y/V.y;uint i=t>g?0:q.x;t=min(t,g);float3 x=E+V*t,n=float3(0,1,0);int mm=gMat;
  {float a=a0+(id.x*4+2)*s,b=b0-(id.y*8+4)*s;float3 F=R*a+U*b-V*FAR;float t0=-F.y/V.y;if(LAND[3]>0)t0=t;o.ground=groundAt(F.x+V.x*t0,F.z+V.z*t0);}
  if(i){Prim p=P[i-1];Hit h=again(p,E,V,t,cutOf(i-1),px);if(p.k==4&&h.m!=-2)h.m=h.n.y<.74?p.m:gMat;n=p.X*h.n.x+p.Y*h.n.y+p.Z*h.n.z;mm=h.m==-2?capM:h.m==-3?capM-1:h.m>=0?h.m:p.m2>=0&&abs(h.n.z)>.9?p.m2:p.m;}
  float3 l=x+n*.55;o.mat=mm;o.face=n.y>.6?0:abs(n.z)>abs(n.x)?1:2;o.ao=mm==capM?1:open(l,n);
  uint ll[8]={0,0,0,0,0,0,0,0},ln=0;float lw[16]={0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0};uint2 of=lampsAt(x);
  // where more than sixteen shine on one place, the brightest sixteen there
  [loop]for(uint k=0;k<of.y-of.x;k++){Lamp L=LA[LIST[of.x+k]];float3 d=L.p-x;float D=dot(d,d);if(D>=L.r*L.r)continue;float w=1-sqrt(D)/L.r;w*=w*dot(L.c,1)/(1+D*.07);uint at=ln;if(ln==16){at=0;[loop]for(uint j=1;j<16;j++)if(lw[j]<lw[at])at=j;if(lw[at]>=w)continue;}
    if(L.glass?x.y<L.p.y+1&&!i||n.y>.9:seen(l,L.p)){uint s=at&1?16:0;ll[at>>1]=ll[at>>1]&~(65535u<<s)|k<<s;lw[at]=w;if(ln<16)ln++;}}
  o.n=ln|of.x<<5;[unroll]for(int j=0;j<8;j++)o.l[j]=ll[j];
  CEW[id.y*cols+id.x]=o;}
// ---- all 32 rays of a character, then the character that has the shape of their light
groupshared float4 gc[32];groupshared uint gg[32];groupshared float2 gb[32];
float tone(float v,float k){v*=1.22*k;return v*(1+.25*v)/(1+.78*v);}
uint pack(uint c,float3 v){uint3 q=uint3(clamp(v*255,0,255))&252;return c<<24|q.x<<16|q.y<<8|q.z;}
uint dim(uint p,float k){uint3 q=min(252,uint3(uint3(p>>16&255,p>>8&255,p&255)*k));return(p&0xff000000)|q.x<<16|q.y<<8|q.z;}
[numthreads(4,8,1)]void shade(uint3 G:SV_GroupID,uint3 L:SV_GroupThreadID,uint ix:SV_GroupIndex){
  uint c=G.y*cols+G.x;Cell C=CE[c];const float calm=1-turning;float4 gd=GR[C.ground];uint kind=(uint)gd.w;uint2 px=G.xy*uint2(4,8)+L.xy;float3 E=R*(a0+(px.x+.5)*s)+U*(b0-(px.y+.5)*s)-V*FAR;uint2 q=SEEN.Load(int3(px,0));float tg=level(E,V),t=q.x?asfloat(q.y):1e9;if(!q.x&&tg>FARTHEST)tg=-E.y/V.y;uint i=t>tg?0:q.x;t=min(t,tg);
  float3 x=E+V*t,n=float3(0,1,0),r;float em=0,own=0;int mm=gMat;
  // sloping land is ground as well, until it is too steep for anything to grow on it
  Prim p=(Prim)0;Hit h=(Hit)0;bool ground=!i;if(i){p=P[i-1];h=again(p,E,V,t,cutOf(i-1),px);ground=p.k==4&&h.m!=-2&&h.n.y+(noise(x.xz*1.7+x.y)-.5)*.16>.74;if(p.k==3&&h.s>=0){Piece b=PI[h.s];p.tint=b.tint;p.c=b.c;p.cloth=b.how&4?1:0;}}
  if(ground){
    if(kind==0)r=gd.rgb*(.55+.95*noise(x.xz*.35)*(.6+.8*noise(x.x*1.7+9,x.z*1.7)));
    else if(kind==1){float w=floor(x.z/.42),u=x.x/.5+((int)w&1)*.5,a=floor(u),fx=u-a-.5,fz=x.z/.42-w-.5,tt=hash(a,w),d=max(abs(fx)*1.05,abs(fz)*1.08)+(noise(x.xz*5)-.5)*.14,h=(d>.45?.42:1)*(.72+.3*tt)*(.62+.62*noise(x.xz*.35));n=normalize(float3(fx*(d>.3?.9:.25)+(noise(x.xz*9)-.5)*.3+(tt-.5)*.2,1,fz*(d>.3?.9:.25)+(noise(x.zx*9)-.5)*.3));r=gd.rgb*h;if(d>.45)r.xz*=.8;}
    else if(kind==2)r=gd.rgb;
    else if(kind==3){float w=floor(x.z/.3),f=x.z/.3-w;r=gd.rgb*(f<.12?.45:1)*(.75+.4*hash(w,floor(x.x/3+hash(w,0)*3)))*(.85+.3*noise(x.x*1.4,x.z*12));}
    else{float a=noise(x.xz*4.2),b=noise(x.xz*9);r=gd.rgb*(.45+.9*a)*(b>.62?1.5:.9);n=normalize(float3((noise(x.x*7,x.z*7+3)-.5)*1.1,1,(noise(x.x*7+5,x.z*7)-.5)*1.1));}
    if(i)n=normalize(h.n+float3(n.x,0,n.z)/max(n.y,.2));}
  else{n=p.X*h.n.x+p.Y*h.n.y+p.Z*h.n.z;mm=h.m==-2?capM:h.m==-3?capM-1:h.m>=0?h.m:p.m2>=0&&abs(h.n.z)>.9?p.m2:p.m;float3 l=x-p.o;float4 A=paint(mm,p,h,float3(dot(p.X,l),dot(p.Y,l),dot(p.Z,l)),x);r=A.rgb;em=A.w;own=capG>=0&&(int)p.g==capG?.42:0;Matter M=MT[mm];
    if(M.type==26||M.type==27||em>0&&M.flags&4){em*=glow;float g=dot(r,float3(.3,.5,.2));r=lerp(r,g,M.type==26?.58:.3)*(M.type==26?.72:1);}
    else if(M.type==25)r*=float3(.55,.5,.5);
    else if(p.leaf>0){float c1=noise(x.x*2.3+x.y*1.7,x.z*2.3-x.y*1.9)-.5,c2=noise(x.z*2.1+x.y*2.3,x.x*2.2+x.y*1.1)-.5,c3=noise(x.x*2.6-x.z*1.3,x.y*2.6)-.5;n=normalize(float3(n.x*.75+c1*1.6+(hash(x*9)-.5)*.7,n.y*.6+.3+c3*1.7,n.z*.75+c2*1.6+(hash(x.zxy*9)-.5)*.7));r*=.62+.9*(c1+c3+.35);}
    else if(M.rough>0&&(M.flags&8||!(em>0))){float k=M.rough*calm,a1=noise(x.x*7.1+x.y*5.3,x.z*7.3-x.y*4.9)-.5,a2=noise(x.z*6.7+x.y*6.1,x.x*6.9+x.y*3.7)-.5,a3=noise(x.x*17+x.z*13,x.y*18)-.5;n=normalize(n+float3((a1+a3*.7)*k,(a2+a3*.4)*k*.7,(a2-a3*.7)*k));
      if(n.y<.5){float st=noise((x.x+x.z)*2.7,x.y*.22+7),up=LAND[3]>0?p.k==4?2.4:max(0,x.y-high(x.xz)):x.y,w=st>.56?1-(st-.56)*2.2:1;r*=w*float3(1,1,1.01);r=lerp(r,float3(.12,.19,.13),clamp(1.15-up*.55-noise(x.x*1.3+x.z*.9,x.y*1.1)*1.5,0,.7));}
      else r=lerp(r,float3(.15,.2,.15),clamp(noise(x.x*.8,x.z*.8+3)*2-1.15,0,.5));}}
  // what the weather and the fire left on it
  float3 glowing=0;float3 lies=wearAt(x,n.y);if(parts.x&&ground&&kind==2)lies.x=1;
  if(lies.x>0&&mm!=capM){r*=1-.42*lies.x;if(ground&&lies.y>.12&&kind!=2){float d=saturate(lies.y*2.2-noise(x.xz*1.3)*1.1);r=lerp(r,float3(.17,.22,.27)+.12*noise(x.x*2.1,x.z*5),d*.8);n=normalize(lerp(n,float3(0,1,0),d));}}
  if(lies.z>0&&mm!=capM&&!(ground&&kind==2)){float k=saturate((lies.z*1.5-noise(x.xz*1.1)*.55-noise(x.xz*4.7)*.2)*2.2)*smoothstep(.3,.62,n.y+(p.leaf>0?.25:0));r=lerp(r,float3(.74,.78,.86),k);n=normalize(lerp(n,float3(n.x*.3,1,n.z*.3),k*.6));if(k>.5)mm=ground?mm:mm;}
  [branch]if(BURN[0]){uint cell,b=faceAt(x,n,cell);float soot=(cell&255)/255.0,hot=(cell>>8&255)/255.0,ch=(MT[max(mm,0)].flags&16)?b/253.0:0;r*=1-.8*soot;r=lerp(r,float3(.035,.03,.028)*(.6+.9*noise(x.x*9+x.y*7,x.z*9)),saturate(ch*1.2));glowing=float3(1,.34,.07)*hot*hot*(.35+.9*noise(x.x*6+x.y*5,x.z*6-x.y*4))*(ch>.02?1.1:.35);}
  float sl=dot(n,sun),sh=sl>0?sl*lit(x+n*.14):0,am=(.42+.58*C.ao)*(.72+.28*n.y+(abs(n.x)>.3?.5*abs(n.x):0))+own;
  if(mm==capM){float k=noise(x.x*2.6+noise(x.z*2.1,x.x*1.3)*1.4,x.z*2.6);r=float3(.062,.060,.057)*(abs(k-.5)<.045?.35:1)*(.7+.6*hash(float3(floor(k*9),floor(x.x*.9),floor(x.z*.9))));em=1;}
  float3 l=amb*am+col*sh+em,f=0;[loop]for(uint k=0;k<(C.n&31);k++){Lamp A=LA[LIST[(C.n>>5)+(C.l[k>>1]>>(k&1?16:0)&65535)]];float3 d=A.p-x;float D=max(length(d),1e-4),w=1-D/A.r;if(w<=0)continue;f+=A.c*(w*w*(2.6/(1+D*D*.07))*(A.glass?1:max(.12,dot(n,d)/D))*fire);}
  float3 fires=0;[loop]for(uint z=0;z<WEAR[7];z++){float4 A=asfloat(uint4(WEAR[16+z*4],WEAR[17+z*4],WEAR[18+z*4],WEAR[19+z*4]));float3 d=A.xyz-x;float D=max(length(d),1e-4),w=1-D/(7+2.6*sqrt(A.w));if(w<=0)continue;fires+=float3(1,.52,.2)*(w*w*min(2.4,.5+.4*sqrt(A.w))*max(.14,dot(n,d)/D)*flick);}f+=fires/(1+fires.x*.45);
  float3 v=r*(l+f)+glowing;gc[ix]=float4(tone(v.x,tint.x),tone(v.y,tint.y),tone(v.z,tint.z),dot(f,1)/max(dot(l+f,1),1e-6));gg[ix]=ground?1:0;
  GroupMemoryBarrierWithGroupSync();
  // the shape: every ray tries its share of the glyphs
  float m=0;float3 mean=0;uint grounds=0;{[loop]for(uint k=0;k<32;k++){mean+=gc[k].rgb/32;grounds+=gg[k];}}const float3 W=float3(.32,.52,.16);m=dot(mean,W);float dev=0;{[loop]for(uint k=0;k<32;k++){float d=dot(gc[k].rgb,W)-m;dev+=d*d;}}dev=sqrt(dev/32);
  gb[ix]=float2(-1,0);bool plain=grounds>=25&&(kind==0||kind==2),shaped=!plain&&dev>.035+m*.2;if(shaped){[loop]for(uint g=ix;g<glyphs;g+=32){float w=0;[loop]for(uint k=0;k<32;k++)w+=GL[g].z[k]*dot(gc[k].rgb,W);if(w>gb[ix].x)gb[ix]=float2(w,g);}}
  GroupMemoryBarrierWithGroupSync();if(ix)return;
  float2 b=-1;uint e0;[loop]for(e0=0;e0<32;e0++)if(gb[e0].x>b.x)b=gb[e0];float fl=0;[loop]for(e0=0;e0<32;e0+=5)fl+=gc[e0].w/7;
  float2 X=float2(kx+(int)G.x,ky+(int)G.y);float d0;{float3 e=R*(a0+(G.x*4+1.5)*s)+U*(b0-(G.y*8+4.5)*s)-V*FAR;float g=level(e,V);uint2 z=SEEN.Load(int3(G.x*4+1,G.y*8+4,0));if(!z.x&&g>FARTHEST)g=-e.y/V.y;d0=min(g,z.x?asfloat(z.y):1e9);float3 y=e+V*d0;
    uint4 O;O.z=asuint(d0);O.w=0;
    if(plain){float2 w=float2((y.x-y.z)*.70710678,(y.x+y.z)*.35355339);float h=hash(X.x,X.y);
      if(kind==0){float v1=hash(float3(X,5)),w1=hash(float3(floor(X.x/2),X.y,8)),q1=lerp(1.2,(.35+1.9*v1*v1+.8*w1)*(hash(float3(X,11))<.8?1:.25),calm),a=(t-grew)*.7,z1=frac(h*97),s1=sin(w.x*.42+w.y*.31-a)*.42+sin(w.x*.13-w.y*.21+a*.4)*.25+(h-.5)*1.75;
        uint ch=s1<-.62?47:s1<-.3?(z1<.6?47:40):s1<0?(z1<.62?124:z1<.82?39:33):s1<.3?(z1<.5?124:z1<.75?41:44):s1<.62?(z1<.6?92:41):92;O.x=hash(float3(X,17))>.9965?pack(42,float3(.62,.66,.6)*(.3+mean.g*2)):pack(z1>.93?46:ch,mean*q1*1.35);O.y=pack(0,mean*float3(.16,.16,.18));}
      else{float s1=sin(w.x*.9+w.y*2.3+(t-grew)*.6)+sin(w.x*-.6+w.y*3.1-(t-grew)*.45)*.8+h*.8;O.x=dim(pack(s1>1.6?126:s1>.8?45:s1>-.3?95:32,mean*2),s1>1.6?3.4:s1>.8?1.7:1);O.y=pack(0,mean*.5);}}
    else{if(shaped&&b.x/(dev*5.657)>.4){Glyph g=GL[(uint)b.y];float w=0;float3 a=0,o=0;[loop]for(e0=0;e0<32;e0++){w+=g.m[e0];a+=gc[e0].rgb*g.m[e0];o+=gc[e0].rgb*(1-g.m[e0]);}O.x=pack(g.c,a/w*1.6);O.y=pack(0,o/(32-w)*.3);}
      else{uint4 S=MT[C.mat==(uint)gMat?gMat+1+(kind==1?0:kind==3?1:2):C.mat].set[C.face];uint j=(uint)clamp(pow(max(m,0),.6)*9.5+lerp(1.5,hash(X.x,X.y)*3,calm)-1,0,9);O.x=pack(S[j>>2]>>(j&3)*8&255,mean*1.95);O.y=pack(0,mean*.24);}
      if(fl*255>90)O.x=dim(O.x,1+fl*(flick-1));}
    OUT[c]=O;}}
// A house somebody of here built (bit 31 of its hero) stands in the picture like what the world was made with: it is drawn before everybody else and leaves how far away it is,
// so whoever is behind its wall or under its roof is hidden by it, character by character.
float before(int2 at){uint4 O=OUT[uint(at.y)*cols+uint(at.x)];return O.w&&FI[O.w-1].hero>>31?asfloat(O.z):1e9;}
// ---- people and animals: one flowing surface, walked up to by each ray; field.first says where their limbs are
// what has flat sides (form 1; narrower to its top by deck, toward the side ph says), a wheel or a drum (2: ra its hollow, rb how thick around that), a hull (3: half as wide as ra, half as long as rb, hollow down to deck)
float made(Limb p,float3 d){float3 v=float3(dot(p.x,d),dot(p.y,d)-p.h*.5,dot(p.z,d));if(p.form<1.5){float w=p.ra;if(p.deck>0){float k=p.deck*saturate(v.y/p.h+.5);v.x-=p.ph*w*k;w*=1-k;}float3 q=abs(v)-float3(w,p.h*.5,p.rb)+.012;return length(max(q,0))+min(max(q.x,max(q.y,q.z)),0)-.012;}
  if(p.form<2.5){float2 q=float2(p.ra>0?abs(length(v.xz)-p.ra-p.rb*.5)-p.rb*.5:length(v.xz)-p.rb,abs(v.y)-p.h*.5);return length(max(q,0))+min(max(q.x,q.y),0);}
  float z=v.z/p.rb,y=saturate(v.y/p.h+.5),b=p.ra*(z>0?max(0,1-pow(z,2.3)):sqrt(max(0,1-pow(-z,4.5))))*(.6+.4*y),top=p.h*(.5+.4*z*z),o=max(max(abs(v.x)-b,v.y-top),max(-p.h*.5-v.y,abs(v.z)-p.rb));o=max(o,-max(max(abs(v.x)-b+.08,p.h*(p.deck-.5)-v.y),abs(v.z)-p.rb+.12));return o*.6;}
float limb(Limb p,float3 q){float3 d=q-p.a;if(p.form>0)return made(p,d);float x=dot(p.x,d)/p.sx,y=dot(p.y,d),z=dot(p.z,d)/p.sz,l=sqrt(x*x+z*z),e;if(p.h<.001)e=sqrt(l*l+y*y)-p.ra;else{float k=-p.B*l+p.A*y;e=k<0?sqrt(l*l+y*y)-p.ra:k>p.A*p.h?sqrt(l*l+(y-p.h)*(y-p.h))-p.rb:l*p.A+y*p.B-p.ra;}
  if(p.fold>0){float t=clamp(1-y/max(p.h,1e-4),0,1.15),a=atan2(x,z);e+=p.fold*t*(sin(a*p.n+p.ph+sin(y*5+a*2)*.6)*.65+sin(a*p.n*2.3+1.7+y*3)*.35);}return e*p.s;}
groupshared uint nn;groupshared uint nl[160];groupshared float4 fa[32];groupshared float3 fb[32];groupshared float3 fc[32];groupshared float fz[32];
float field(float3 q,out uint mat){float best=1e9,d=1e9,md1=1e9;uint g=~0u,m=0;mat=0;[loop]for(uint i=0;i<nn;i++){Limb p=LI[nl[i]];if(p.g!=g){if(d<best){best=d;mat=m;}d=1e9;md1=1e9;g=p.g;}float e=limb(p,q);if(e<md1){md1=e;m=p.m;}if(d>1e8)d=e;else{float h=saturate(.5+.5*(e-d)/p.k);d=lerp(e,d,h)-p.k*h*(1-h);}}if(d<best){best=d;mat=m;}return best;}
float3 body(Figure f,float3 v){return float3(v.x*f.cy-v.z*f.sy,v.y,v.x*f.sy+v.z*f.cy);}
// the light where somebody stands
[numthreads(1,1,1)]void stand(uint3 id:SV_DispatchThreadID){Figure f=FI[id.x];float3 w=0;uint2 of=lampsAt(f.p);[loop]for(uint i=of.x;i<of.y;i++){Lamp L=LA[LIST[i]];if(L.glass||distance(L.p,f.p)>=L.r||!seen(f.p+float3(0,.8,0),L.p))continue;float d=distance(L.p,f.p+float3(0,1.2,0)),k=max(0,1-d/L.r);w+=L.c*(k*k*(2.6/(1+d*d*.07))*.75*fire*flick);}FLW[id.x*2]=float4(w,lit(f.p+float3(0,.25,0)));FLW[id.x*2+1]=lit(f.p+float3(0,1.7,0));}
// their shadow on what is near their feet; one thread a character
[numthreads(4,4,1)]void cast(uint3 id:SV_DispatchThreadID,uint ix:SV_GroupIndex,uint3 G:SV_GroupID){Figure f=FI[who];int2 at=int2(f.x0,f.y0)+int2(id.xy);float3 Q=body(f,sun);
  // the limbs this group of characters may stand in the shadow of: all of them
  if(!ix)nn=min(f.count,160);[unroll]for(uint w=0;w<10;w++)nl[ix*10+w]=f.first+ix*10+w;GroupMemoryBarrierWithGroupSync();
  if(at.x<0||at.y<0||at.x>=(int)cols||at.y>=(int)rows||id.x>=(uint)f.w||id.y>=(uint)f.h)return;uint c=at.y*cols+at.x;uint4 O=OUT[c];float3 x=R*(a0+(at.x*4+2)*s)+U*(b0-(at.y*8+4)*s)+V*(asfloat(O.z)-FAR)-f.p;float far=(f.hero>>1&65535)*.25;if(abs(x.y)>.7||dot(x.xz,x.xz)>max(25,far*far*2.5))return;float3 p=body(f,x);float l=1,t=.04;uint m;[loop]for(int k=0;k<(far>4?44:26)&&t<max(3.6,far);k++){float d=field(p+Q*t,m);l=min(l,d*20/t);if(l<.02){l=0;break;}t+=max(.03,d*.9);}
  if(l>.94)return;float k0=min(.86,.3+FL[who*2].w*.6);O.x=dim(O.x,1-(1-l)*k0);O.y=dim(O.y,1-(1-l)*k0);OUT[c]=O;}
[numthreads(4,8,1)]void folk(uint3 G:SV_GroupID,uint3 L:SV_GroupThreadID,uint ix:SV_GroupIndex){Figure f=FI[who];int2 at=int2(f.bx,f.by)+int2(G.xy);bool on=at.x>=0&&at.y>=0&&at.x<(int)cols&&at.y<(int)rows;
  float2 ca=float2((at.x-f.X+.5)*cw,-(at.y-f.Y+.5)*2*cw);float3 r=body(f,R),u=body(f,U),v=body(f,V),Q=body(f,sun);if(!ix)nn=0;GroupMemoryBarrierWithGroupSync();
  // the limbs near this character, in order
  if(!ix&&on){uint n=0;[loop]for(uint i=0;i<f.count&&n<160;i++){Limb p=LI[f.first+i];float2 d=float2(dot(r,p.c),dot(u,p.c))-ca;if(dot(d,d)<(p.R+cw*1.13+.04)*(p.R+cw*1.13+.04))nl[n++]=f.first+i;}nn=n;}GroupMemoryBarrierWithGroupSync();fa[ix]=0;fb[ix]=0;fc[ix]=0;fz[ix]=1e9;
  float back=1e9,d0=dot(V,f.p)+FAR;
  if(on&&nn){float2 o=float2(at.x-f.X+(L.x+.5)/4,-(at.y-f.Y+(L.y+.5)/8)*2)*cw;float3 E=r*o.x+u*o.y;float far=max(3.4,(f.hero>>1&65535)*.25),t=-far,d=1,least=max(.0022,cw*.01);uint m=0;bool hit=false;[loop]for(int g=0;g<(far>4?110:56);g++){d=field(E+v*t,m);if(d<least){hit=true;break;}t+=max(.003,d*.88);if(t>far)break;}
    float3 p=E+v*t;if(hit&&p.y>-.03){uint z;float4 C=SKIN[m*2];float wv=SKIN[m*2+1].x;const float e=.004;float g1=field(p+float3(e,-e,-e),z),g2=field(p+float3(-e,-e,e),z),g3=field(p+float3(-e,e,-e),z),g4=field(p+e,z);float3 n=normalize(float3(g1-g2-g3+g4,-g1-g2+g3+g4,-g1+g2-g3+g4));
      float ns=noise(p.x*26+p.z*19,p.y*24)-.5,n2=hash(p*130)-.5;n=normalize(n+float3(ns*wv*.7,n2*wv*.5,-ns*wv*.6));float oc=clamp(field(p+n*.05,z)/.05*.45+field(p+n*.15,z)/.15*.55,.12,1),sd1=dot(n,Q);if(sd1>0){float l=1,tt=.03;[loop]for(int k=0;k<12&&tt<1.3;k++){float a=field(p+Q*tt,z);l=min(l,a*9/tt);if(l<.03){l=0;break;}tt+=max(.025,a);}sd1*=saturate(l);}else sd1=0;
      float sp=pow(max(0,dot(n,normalize(Q-v))),26)*C.w*(sd1>0?1:0),fr=pow(1-abs(dot(n,v)),3),up=.55+.45*n.y,tx=1+n2*wv+ns*wv*.8;bool gl=SKIN[m*2+1].y>0;float3 c0=C.rgb*tx,A=gl?C.rgb*2:c0*up*oc+(C.w>.6?.10*oc*(.4+n.y*.6+fr*2):fr*.05*oc),S=gl?0:c0*sd1+sp*.55;fa[ix]=float4(A,1);fb[ix]=S;fc[ix]=c0*oc;
      // what stands before this ray
      uint2 q=SEEN.Load(int3(at*int2(4,8)+int2(L.xy),0));float3 W=R*(a0+(at.x*4+L.x+.5)*s)+U*(b0-(at.y*8+L.y+.5)*s)-V*FAR;back=min(before(at),min(q.x?asfloat(q.y):1e9,level(W,V)));fz[ix]=d0+t;if(back<d0+t-.12)fa[ix].w=2;}}
  GroupMemoryBarrierWithGroupSync();
  uint k,all=0,free=0;[loop]for(k=0;k<32;k++){all+=fa[k].w>0;free+=fa[k].w==1;}bool dark=free<4&&(f.hero&1)&&all>=4;uint cov=dark?all:free;float3 al=0;float m=0;
  // brightness of each ray as the glyph sees it
  float br[32];[loop]for(k=0;k<32;k++){bool y=dark?fa[k].w>0:fa[k].w==1;br[k]=y?dot(fa[k].rgb*.5+fb[k],float3(.32,.52,.16)):0;if(y)al+=fc[k];m+=br[k];}m/=max(cov,1);if(cov<30)[loop]for(k=0;k<32;k++)br[k]=(dark?fa[k].w>0:fa[k].w==1)?.25+br[k]*.6:0;float mm=0,dev=0;[loop]for(k=0;k<32;k++)mm+=br[k]/32;[loop]for(k=0;k<32;k++)dev+=(br[k]-mm)*(br[k]-mm);dev=sqrt(dev/32);
  gb[ix]=float2(-1,0);bool shaped=cov>=4&&dev>.006+mm*.1;if(shaped){[loop]for(uint g=ix;g<glyphs;g+=32){float w=0;[loop]for(k=0;k<32;k++)w+=GL[g].z[k]*br[k];if(w>gb[ix].x)gb[ix]=float2(w,g);}}
  GroupMemoryBarrierWithGroupSync();if(ix||cov<4||!on)return;float2 b=-1;[loop]for(k=0;k<32;k++)if(gb[k].x>b.x)b=gb[k];bool sh=shaped&&b.x/(dev*5.657)>.4;static const uint BODY[3]={0x3d3b3a2e,0x25786f2b,0x40382623};uint j=(uint)clamp(pow(m,.5)*13,0,11),ch=sh?GL[(uint)b.y].c:BODY[j>>2]>>(j&3)*8&255;
  float w=1e-6,o=1e-6;float3 a1=0,b1=0,c1=0,d1=0;[loop]for(k=0;k<32;k++){if(!(dark?fa[k].w>0:fa[k].w==1))continue;float h=sh?GL[(uint)b.y].m[k]:.5;w+=h;o+=1-h;a1+=fa[k].rgb*h;b1+=fb[k]*h;c1+=fa[k].rgb*(1-h);d1+=fb[k]*(1-h);}
  float4 f0=FL[who*2],f1=FL[who*2+1];float sv=lerp(f0.w,f1.w,saturate(-(at.y-f.Y)*2*cw/1.6))*1.35,q0=dark?.42:1;float3 A=amb*float3(4.3,4.1,3.7)+float3(.22,.2,.2),g=al/cov*f0.rgb*2,F=q0*(1.5*(min(a1/w,1.7)*A+min(b1/w,1.7)*col*sv)+g),K=q0*(1.5*(min(c1/o,1.7)*A+min(d1/o,1.7)*col*sv)+g);F=F*(1+.12*F)/(1+.55*F);K=K*(1+.12*K)/(1+.55*K);
  uint c=at.y*cols+at.x;uint4 O=OUT[c];O.x=dim(pack(ch,F),1.28);if(cov>24)O.y=dim(pack(0,K),.62);O.w=who+1;if(f.hero>>31){float z=1e9;[loop]for(k=0;k<32;k++)if(fa[k].w==1)z=min(z,fz[k]);if(z<1e8)O.z=asuint(z);}OUT[c]=O;}
// ---- people and animals that are drawn: a picture that always turns to the eye and stands where they stand. Of such a figure cy is how many metres a pixel is (some three pixels to a character, each the root of its colour), sy by how much of a character
// it stands lower than its own; first where its picture begins, count how wide and (from bit 16) how high it is; hero: 1 whoever is walked with, bits 1-15 and 16-30 which of its pixels stands on the spot
uint texel(Figure f,float2 m){int2 z=int2(f.count&65535,f.count>>16),q=int2(floor(m.x/f.cy),-1-floor(m.y/f.cy))+int2(f.hero>>1&32767,f.hero>>16&32767);return any(q<0)||any(q>=z)?0:SHEET[f.first+q.y*z.x+q.x];}
// it is written like all the rest, in letters: 32 rays to a character look at the picture, the letter whose strokes lie where it is bright (at its edge: where somebody is) is taken; where
// it is even all over, one as dense as it is bright. The strokes have the colour of what they lie on, and what is dark between them stays behind them, much dimmer
[numthreads(4,8,1)]void drawn(uint3 G:SV_GroupID,uint3 L:SV_GroupThreadID,uint ix:SV_GroupIndex){Figure f=FI[who];int2 at=int2(f.bx,f.by)+int2(G.xy);bool on=at.x>=0&&at.y>=0&&at.x<(int)cols&&at.y<(int)rows;fa[ix]=0;fb[ix]=0;static const float3 LUM=float3(.3,.55,.15);uint k;
  if(on){float2 m=float2(at.x-f.X+(L.x+.5)/4,-(at.y-f.Y-f.sy+(L.y+.5)/8)*2)*cw;uint t=texel(f,m);if(t>>24){float3 g=float3(t&255,t>>8&255,t>>16&255)/255;fa[ix]=float4(g*g,1);fb[ix]=float3(t>>24==128,t>>24==128?1:((t>>24)-129)/126.,0);
    // it stands upright; what is below its foot lies on the ground
    int2 p=at*int2(4,8)+int2(L.xy);uint2 q=SEEN.Load(int3(p,0));float3 W=R*(a0+(p.x+.5)*s)+U*(b0-(p.y+.5)*s)-V*FAR;float back=min(before(at),min(q.x?asfloat(q.y):1e9,level(W,V))),far=dot(V,f.p)+FAR+(m.y>0?-.577*m.y:1.7*m.y);if(back<far-.22)fa[ix].w=2;}
    // who stands beside this character: the ground is darker close to somebody, so that they stand out from it (not what stands before them: a wall they are behind)
    else if(!(ix&5)){[loop]for(int i=0;i<8&&!fa[ix].w;i++){float2 d;sincos(i*TAU/8,d.x,d.y);if(texel(f,m+d*float2(1.3,1.7)*cw)>>24)fa[ix].w=-1;}
      if(fa[ix].w){int2 p=at*int2(4,8)+int2(L.xy);uint2 q=SEEN.Load(int3(p,0));float3 W=R*(a0+(p.x+.5)*s)+U*(b0-(p.y+.5)*s)-V*FAR;if(min(before(at),min(q.x?asfloat(q.y):1e9,level(W,V)))<dot(V,f.p)+FAR+(m.y>0?-.577*m.y:1.7*m.y)-.6)fa[ix].w=0;}}}
  GroupMemoryBarrierWithGroupSync();
  uint all=0,free=0,by=0;[loop]for(k=0;k<32;k++)by+=fa[k].w<0;[loop]for(k=0;k<32;k++){all+=fa[k].w>0;free+=fa[k].w==1;}bool dark=free<4&&(f.hero&1)&&all>=4;uint cov=dark?all:free;float br[32],m=0,top=1e-4;[loop]for(k=0;k<32;k++){br[k]=(dark?fa[k].w>0:fa[k].w==1)?sqrt(dot(fa[k].rgb,LUM)):-1;if(br[k]>=0){m+=br[k];top=max(top,br[k]);}}m/=max(cov,1);
  // how much of each ray's place should be stroke: much where it is light, little in a fold, none where nobody is. The letter that comes nearest to that
  [loop]for(k=0;k<32;k++)br[k]=br[k]<0?-.12:(.2+.58*pow(abs(fb[k].y),1.3))*pow(abs(br[k]/top),1.2);
  gb[ix]=float2(-1e9,0);if(cov>=4){[loop]for(uint g=ix;g<glyphs;g+=32){float w=0;[loop]for(k=0;k<32;k++){float h=GL[g].m[k];w+=h*(2*br[k]-h);}if(w>gb[ix].x)gb[ix]=float2(w,g);}}
  GroupMemoryBarrierWithGroupSync();if(ix||!on)return;uint c=at.y*cols+at.x;uint4 O=OUT[c];if(cov<4){if(by&&!all){O.x=dim(O.x,.5);O.y=dim(O.y,.5);OUT[c]=O;}return;}
  float2 b=-1e9;[loop]for(k=0;k<32;k++)if(gb[k].x>b.x)b=gb[k];uint gl=(uint)b.y,ch=GL[gl].c;
  float w=1e-6,o=1e-6,own=0;float3 a1=0,c1=0;[loop]for(k=0;k<32;k++){if(!(dark?fa[k].w>0:fa[k].w==1))continue;float h=GL[gl].m[k]+.01;w+=h;o+=1-h;a1+=fa[k].rgb*h;c1+=fa[k].rgb*(1-h);own+=fb[k].x;}a1/=w;c1/=o;
  float4 f0=FL[who*2],f1=FL[who*2+1];float sv=lerp(f0.w,f1.w,saturate(-(at.y-f.Y)*2*cw/1.6)),q0=dark?.42:1;float3 A=amb*float3(4.0,3.9,3.6)+float3(.22,.21,.22),l=1.5*(A*.58+col*sv*.5)+f0.rgb*1.8;l*=2/(1+.34*max(l.x,max(l.y,l.z)));if(own*2>cov)l=2.6;l*=q0;
  float3 F=a1*l*2.6+.03*l*(a1/max(dot(a1,LUM),.01)),K=c1*l;F=F*(1+.12*F)/(1+.55*F);K=K*(1+.12*K)/(1+.55*K);O.x=dim(pack(ch,F),1.4);O.y=cov>20?dim(pack(0,K),.42):dim(O.y,.5);O.w=who+1;OUT[c]=O;}
// its shadow: the same picture laid along the ground away from the sun, and what is dark about its feet
[numthreads(4,4,1)]void drop(uint3 id:SV_DispatchThreadID){Figure f=FI[who];int2 at=int2(f.x0,f.y0)+int2(id.xy);if(at.x<0||at.y<0||at.x>=(int)cols||at.y>=(int)rows||id.x>=(uint)f.w||id.y>=(uint)f.h)return;uint c=at.y*cols+at.x;uint4 O=OUT[c];float3 x=R*(a0+(at.x*4+2)*s)+U*(b0-(at.y*8+4)*s)+V*(asfloat(O.z)-FAR)-f.p;if(abs(x.y)>.7)return;
  float flat_=max(length(sun.xz),.05);float2 Q=sun.xz/flat_;float away=-dot(x.xz,Q),up=(away*sun.y/flat_+x.y)*.866,side=dot(x.xz,float2(-Q.y,Q.x)),l=0;
  if(away>-.12)[loop]for(int k=0;k<5;k++)l+=(texel(f,float2(side,max(up,.02))+float2(k==1?.03:k==2?-.03:0,k==3?.03:k==4?-.03:0)*(1+away))>>24?1:0)/5.0;l*=min(.8,.22+FL[who*2].w*.6)*saturate(1.15-away*.2);
  float r=min(.34,(f.count&65535)*f.cy*.34);l=max(l,.55*(1-smoothstep(r*.45,r,length(x.xz))));if(l<.04)return;O.x=dim(O.x,1-l);O.y=dim(O.y,1-l);OUT[c]=O;}
