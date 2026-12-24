(function(){
  var list=document.getElementById('list'),last='',timer=0;
  mint.on('tasksMem',function(d){document.getElementById('mem').textContent=d.memMb;document.getElementById('priv').textContent=d.privateMb});
  // タブの一覧は変化したときに本体から届く。ここではメモリだけを、画面が見えている間に測り直す。
  function watch(){
    clearInterval(timer);timer=0;
    if(document.visibilityState!=='visible')return;
    mint.send('getTasks');mint.send('getTaskMem');timer=setInterval(function(){mint.send('getTaskMem')},5000);
  }
  document.addEventListener('visibilitychange',watch);
  mint.on('tasksData',function(d){
    var sig=JSON.stringify(d.tabs||[]);if(sig===last)return;last=sig;list.textContent='';
    (d.tabs||[]).forEach(function(t){
      var sleep=t.state.indexOf('スリープ')===0;
      var acts=[];
      if(!t.active&&!sleep)acts.push(mint.el('button',{class:'btn small',text:'スリープ',onclick:function(){mint.send('sleepTab',{index:t.index})}}));
      acts.push(mint.el('button',{class:'btn small danger',text:'閉じる',onclick:function(){mint.send('closeTabIdx',{index:t.index})}}));
      list.appendChild(mint.el('div',{class:'item'},[mint.fav(t.url,t.title),mint.el('div',{class:'grow'},[mint.el('div',{class:'t ellipsis',text:t.title||'(無題)'}),mint.el('div',{class:'s ellipsis',text:t.url})]),mint.el('span',{class:'badge'+(sleep?'':''),text:t.state})].concat(acts)));
    });
  });
  document.getElementById('re').addEventListener('click',function(){last='';mint.send('getTasks')});
  document.getElementById('trim').addEventListener('click',function(){mint.send('trimMemory')});
  watch();
})();
