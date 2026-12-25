title('')
map(70,46,',')
path('.',[[-70,30],[-20,14],[0,6],[24,-6],[70,-34]],4)
const rock=(o,k)=>{ball(0,.1,0,.5+hash(k,1),.35+hash(k,2)*.4,'rock');ball(.7,.05,.3,.35,.25,'rock')}
const bush=(o,k)=>{for(let i=0;i<4;i++)leaves((hash(k,i)-.5)*1.4,.4+hash(i,k)*.4,(hash(k,i+9)-.5)*1.4,.6,.5,{color:[.2,.36,.27],thin:.3})}
put(Array.from({length:26},(_,k)=>[(hash(k,3)-.5)*120,(hash(k,4)-.5)*150]),rock,{})
put(Array.from({length:40},(_,k)=>[(hash(k,5)-.5)*124,(hash(k,6)-.5)*160]),bush,{})
put([3,1],()=>{for(let i=0;i<7;i++)ball(Math.cos(i*.9)*.7,.05,Math.sin(i*.9)*.7,.2,.16,'rock',{soft:true});fire(0,.1,0,{size:1.1})},{})
folk('@',{at:[0,3]})
