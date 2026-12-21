(function(){
  var W=window.chrome&&window.chrome.webview,H={};
  function esc(s){return String(s==null?'':s).replace(/[&<>"']/g,function(c){return{'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]})}
  function el(tag,attrs,kids){
    var e=document.createElement(tag);
    if(attrs)for(var k in attrs){
      if(k==='class')e.className=attrs[k];
      else if(k==='text')e.textContent=attrs[k];
      else if(k.slice(0,2)==='on')e.addEventListener(k.slice(2),attrs[k]);
      else if(attrs[k]!==false&&attrs[k]!=null)e.setAttribute(k,attrs[k]);
    }
    (kids||[]).forEach(function(c){if(c==null)return;e.appendChild(typeof c==='string'?document.createTextNode(c):c)});
    return e;
  }
  var tt;
  function toast(t){
    var x=document.getElementById('toast');
    if(!x){x=el('div',{id:'toast',class:'toast'});document.body.appendChild(x)}
    x.textContent=t;x.classList.add('show');clearTimeout(tt);tt=setTimeout(function(){x.classList.remove('show')},2600);
  }
  function bytes(n){n=Number(n)||0;if(n<1024)return n+' B';if(n<1048576)return Math.round(n/1024)+' KB';if(n<1073741824)return (Math.round(n/104857.6)/10)+' MB';return (Math.round(n/107374182.4)/10)+' GB'}
  var COLORS=['#1a73e8','#d93025','#188038','#e37400','#9334e6','#007b83','#c5221f','#3367d6'];
  function color(s){var h=0;s=String(s||'');for(var i=0;i<s.length;i++)h=(h*31+s.charCodeAt(i))|0;return COLORS[Math.abs(h)%COLORS.length]}
  function host(u){try{return new URL(u).hostname.replace(/^www\./,'')}catch(e){return String(u||'')}}
  function fav(u,title){var t=(title||host(u)||'?').trim();var f=el('span',{class:'fav',text:(Array.from(t)[0]||'?').toUpperCase()});f.style.background=color(host(u));return f}
  window.mint={
    send:function(cmd,extra){if(W)W.postMessage(Object.assign({cmd:cmd},extra||{}))},
    on:function(cmd,fn){H[cmd]=fn},
    esc:esc,el:el,toast:toast,bytes:bytes,color:color,host:host,fav:fav,
    debounce:function(fn,ms){var t;return function(){var a=arguments,s=this;clearTimeout(t);t=setTimeout(function(){fn.apply(s,a)},ms)}}
  };
  if(W)W.addEventListener('message',function(ev){
    var d=ev.data;if(!d||!d.cmd)return;
    if(H[d.cmd])H[d.cmd](d);
    if(d.cmd==='toast')toast(d.text||'完了');
  });
})();
