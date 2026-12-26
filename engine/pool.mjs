// Room in a table that things come into and go from: each takes a stretch of it, and gives it back. When it is full the table grows (grow is told how large it is to be).
export class Pool{constructor(size,grow){this.size=size;this.grow=grow;this.free=[[0,size]];this.used=0}
  take(n){if(!n)return 0;let k=this.free.findIndex(f=>f[1]>=n);if(k<0){const was=this.size,L=this.free.at(-1);this.size=Math.max(was*2,was+n);if(L&&L[0]+L[1]===was)L[1]+=this.size-was;else this.free.push([was,this.size-was]);this.grow(this.size);k=this.free.length-1}
    const f=this.free[k],a=f[0];f[0]+=n;f[1]-=n;if(!f[1])this.free.splice(k,1);this.used+=n;return a}
  give(a,n){if(!n)return;this.used-=n;const F=this.free;let lo=0,hi=F.length;while(lo<hi){const m=(lo+hi)>>1;if(F[m][0]<a)lo=m+1;else hi=m}F.splice(lo,0,[a,n]);const next=F[lo+1],last=F[lo-1];if(next&&a+n===next[0]){F[lo][1]+=next[1];F.splice(lo+1,1)}if(last&&last[0]+last[1]===a){last[1]+=F[lo][1];F.splice(lo,1)}}}
