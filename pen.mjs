// Writes to the terminal in a thread of its own: a whole new screen takes the terminal longer to read than the card to draw.
import fs from 'fs';import {parentPort,workerData} from 'worker_threads'
const busy=new Int32Array(workerData);parentPort.on('message',b=>{try{for(let at=0;at<b.length;)at+=fs.writeSync(1,b,at,b.length-at)}catch{}Atomics.store(busy,0,0);Atomics.notify(busy,0);parentPort.postMessage(b,[b.buffer])})
