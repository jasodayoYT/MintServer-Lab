(function(){
  var all=[],list=document.getElementById('list'),q=document.getElementById('q');
  function render(){
    var k=q.value.trim().toLowerCase();list.textContent='';
    var items=all.filter(function(h){return !k||(h.Title||'').toLowerCase().indexOf(k)>=0||(h.Url||'').toLowerCase().indexOf(k)>=0}).slice(0,300);
    if(!items.length){list.appendChild(mint.el('div',{class:'empty',text:all.length?'一致する履歴がありません':'履歴はまだありません'}));return}
    items.forEach(function(h){
      var a=mint.el('a',{class:'t ellipsis',href:'#',text:h.Title||h.Url,onclick:function(e){e.preventDefault();mint.send('navigate',{query:h.Url})}});
      list.appendChild(mint.el('div',{class:'item'},[mint.fav(h.Url,h.Title),mint.el('div',{class:'grow'},[a,mint.el('div',{class:'s ellipsis',text:mint.host(h.Url)+'  ·  '+h.Url})]),mint.el('span',{class:'muted small',text:h.Time||''})]));
    });
  }
  mint.on('historyData',function(d){all=d.items||[];render()});
  q.addEventListener('input',render);
  document.getElementById('clear').addEventListener('click',function(){if(confirm('履歴をすべて削除します。よろしいですか？')){mint.send('clearHistory');all=[];render()}});
  mint.send('getHistory');
})();
