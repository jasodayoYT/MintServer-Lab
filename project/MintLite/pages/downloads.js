(function(){
  var list=document.getElementById('list'),rows={},emptyShown=false;
  // 本体から変化したときだけ届く。行は作り直さず、中身だけ更新する。
  function makeRow(d){
    var info=mint.el('div',{class:'s'});
    var bar=mint.el('div');bar.style.cssText='height:4px;border-radius:2px;background:var(--bg3);margin-top:6px;overflow:hidden';
    var fill=mint.el('div');fill.style.cssText='height:100%;background:var(--blue);width:0;transition:width .4s linear';bar.appendChild(fill);
    var el=mint.el('div',{class:'item'},[mint.fav(d.Url,d.FileName),mint.el('div',{class:'grow'},[mint.el('div',{class:'t ellipsis',text:d.FileName}),info,bar]),mint.el('button',{class:'btn small',text:'フォルダを開く',onclick:function(){mint.send('openDownloadFolder',{path:d.Path})}})]);
    return{el:el,info:info,bar:bar,fill:fill};
  }
  function update(r,d){
    var pct=d.Total>0?Math.min(100,Math.round(d.Received*100/d.Total)):0;
    var text=d.State+' · '+(d.Total>0?mint.bytes(d.Received)+' / '+mint.bytes(d.Total):mint.bytes(d.Received))+' · '+(d.Time||'');
    if(r.info.textContent!==text)r.info.textContent=text;
    r.fill.style.width=pct+'%';
    r.bar.style.display=d.State==='ダウンロード中'?'':'none';
  }
  function render(items){
    if(!items.length){if(!emptyShown){list.textContent='';rows={};list.appendChild(mint.el('div',{class:'empty',text:'このセッションのダウンロードはありません'}));emptyShown=true}return}
    if(emptyShown){list.textContent='';emptyShown=false}
    var next=list.firstChild;
    items.forEach(function(d){
      var r=rows[d.Id];
      if(!r){r=rows[d.Id]=makeRow(d);list.insertBefore(r.el,next)}else next=r.el.nextSibling;
      update(r,d);
    });
  }
  function refresh(){if(document.visibilityState==='visible')mint.send('getDownloads')}
  mint.on('downloadsData',function(d){render(d.items||[])});
  document.getElementById('re').addEventListener('click',function(){mint.send('getDownloads')});
  document.addEventListener('visibilitychange',refresh);
  refresh();
})();
