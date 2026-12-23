(function(){
  var el=mint.el,list=document.getElementById('list'),find=document.getElementById('find'),items=[],editing=null;
  function btn(t,f,cls){return el('button',{class:'btn small '+(cls||''),text:t,onclick:f})}
  function draw(){
    var q=find.value.trim().toLowerCase();list.textContent='';
    var hits=items.filter(function(b){return!q||((b.Title||'')+' '+b.Url).toLowerCase().indexOf(q)>=0});
    if(!hits.length){list.appendChild(el('div',{class:'empty',text:items.length?'一致するブックマークがありません':'ブックマークはまだありません(☆で追加できます)'}));return}
    hits.slice(0,500).forEach(function(b){
      if(editing===b.Url){
        var t=el('input',{type:'text'}),u=el('input',{type:'url'});t.value=b.Title||'';u.value=b.Url;
        list.appendChild(el('div',{class:'item'},[el('div',{class:'grow',style:'display:flex;flex-direction:column;gap:6px'},[t,u]),
          btn('保存',function(){editing=null;mint.send('editBookmark',{url:b.Url,title:t.value,newUrl:u.value})},'primary'),btn('やめる',function(){editing=null;draw()})]));
        return;
      }
      list.appendChild(el('div',{class:'item'},[mint.fav(b.Url,b.Title),
        el('div',{class:'grow'},[el('a',{class:'t ellipsis',style:'display:block',href:b.Url,text:b.Title||b.Url}),el('div',{class:'s ellipsis',text:b.Url})]),
        q?null:btn('↑',function(){mint.send('moveBookmark',{url:b.Url,dir:'up'})},'ghost'),q?null:btn('↓',function(){mint.send('moveBookmark',{url:b.Url,dir:'down'})},'ghost'),
        btn('編集',function(){editing=b.Url;draw()}),btn('削除',function(){mint.send('deleteBookmark',{url:b.Url})},'danger')]));
    });
  }
  find.addEventListener('input',mint.debounce(draw,120));
  document.getElementById('imp').addEventListener('click',function(){mint.send('importBookmarks')});
  document.getElementById('exp').addEventListener('click',function(){mint.send('exportBookmarks')});
  mint.on('bookmarksData',function(d){items=d.items||[];draw()});
  mint.send('getBookmarks');
})();
