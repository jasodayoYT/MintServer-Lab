(function(){
  var list=document.getElementById('list');
  mint.on('tasksData',function(d){
    document.getElementById('mem').textContent=d.memMb;list.textContent='';
    (d.tabs||[]).forEach(function(t){
      var sleep=t.state.indexOf('スリープ')===0;
      var acts=[];
      if(!t.active&&!sleep)acts.push(mint.el('button',{class:'btn small',text:'スリープ',onclick:function(){mint.send('sleepTab',{index:t.index})}}));
      acts.push(mint.el('button',{class:'btn small danger',text:'閉じる',onclick:function(){mint.send('closeTabIdx',{index:t.index})}}));
      list.appendChild(mint.el('div',{class:'item'},[mint.fav(t.url,t.title),mint.el('div',{class:'grow'},[mint.el('div',{class:'t ellipsis',text:t.title||'(無題)'}),mint.el('div',{class:'s ellipsis',text:t.url})]),mint.el('span',{class:'badge'+(sleep?'':''),text:t.state})].concat(acts)));
    });
  });
  document.getElementById('re').addEventListener('click',function(){mint.send('getTasks')});
  document.getElementById('trim').addEventListener('click',function(){mint.send('trimMemory')});
  mint.send('getTasks');setInterval(function(){mint.send('getTasks')},3000);
})();
