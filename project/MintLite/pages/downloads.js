(function(){
  var list=document.getElementById('list');
  function render(items){
    list.textContent='';
    if(!items.length){list.appendChild(mint.el('div',{class:'empty',text:'このセッションのダウンロードはありません'}));return}
    items.forEach(function(d){
      var pct=d.Total>0?Math.min(100,Math.round(d.Received*100/d.Total)):0;
      var info=d.State+' · '+(d.Total>0?mint.bytes(d.Received)+' / '+mint.bytes(d.Total):mint.bytes(d.Received))+' · '+(d.Time||'');
      var bar=null;
      if(d.State==='ダウンロード中'){var b=mint.el('div');b.style.cssText='height:4px;border-radius:2px;background:var(--bg3);margin-top:6px;overflow:hidden';var i=mint.el('div');i.style.cssText='height:100%;background:var(--blue);width:'+pct+'%';b.appendChild(i);bar=b}
      list.appendChild(mint.el('div',{class:'item'},[mint.fav(d.Url,d.FileName),mint.el('div',{class:'grow'},[mint.el('div',{class:'t ellipsis',text:d.FileName}),mint.el('div',{class:'s',text:info}),bar]),mint.el('button',{class:'btn small',text:'フォルダを開く',onclick:function(){mint.send('openDownloadFolder',{path:d.Path})}})]));
    });
  }
  mint.on('downloadsData',function(d){render(d.items||[])});
  document.getElementById('re').addEventListener('click',function(){mint.send('getDownloads')});
  mint.send('getDownloads');setInterval(function(){mint.send('getDownloads')},2000);
})();
