// How much of a file that is still being written can already be run: the ends of its statements, the last one first.
export function ends(s){const E=[],st=[];let i=0,last='';const n=s.length
  while(i<n){const c=s[i],top=st[st.length-1]
    if(top==='`'){if(c==='\\'){i+=2;continue}if(c==='`'){st.pop();last='`'}else if(c==='$'&&s[i+1]==='{'){st.push('{');i++}i++;continue}
    if(c==='/'&&s[i+1]==='/'){const e=s.indexOf('\n',i);if(e<0)break;i=e;continue}
    if(c==='/'&&s[i+1]==='*'){const e=s.indexOf('*/',i);if(e<0)break;i=e+2;continue}
    if(c==="'"||c==='"'){let k=i+1;while(k<n&&s[k]!==c&&s[k]!=='\n')k+=s[k]==='\\'?2:1;if(k>=n)break;i=k+1;last=c;continue}
    if(c==='/'&&(!last||'(,=:[!&|?{};+-*%<>~'.includes(last))){let k=i+1,b=false;while(k<n&&(s[k]!=='/'||b)&&s[k]!=='\n'){if(s[k]==='[')b=true;if(s[k]===']')b=false;k+=s[k]==='\\'?2:1}i=k+1;last='/';continue}
    if(c==='`')st.push('`');else if('([{'.includes(c))st.push(c);else if(')]}'.includes(c)){st.pop();if(c==='}'&&!st.length)E.push(i+1)}
    if(!st.length&&(c===';'||c==='\n'&&last&&!'=,(+-*/&|?:.<>'.includes(last)))E.push(i+1)
    if(c>' ')last=c;i++}
  return E.reverse()}
