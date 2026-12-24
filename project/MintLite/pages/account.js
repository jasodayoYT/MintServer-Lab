(function(){
  var shown={};var auth=document.getElementById('auth'),wrap=document.getElementById('vaultWrap'),vl=document.getElementById('vlist'),isReg=false,last=null;
  function inp(id,type,ph){return mint.el('input',{id:id,type:type,placeholder:ph})}
  function draw(d){
    last=d;auth.textContent='';
    if(d.account){
      auth.appendChild(mint.el('div',{class:'row'},[mint.fav('',d.account.Name),mint.el('div',{class:'grow'},[mint.el('div',{class:'t',text:d.account.Name}),mint.el('div',{class:'muted small',text:d.account.Email})]),mint.el('button',{class:'btn',text:'ログアウト',onclick:function(){mint.send('logout')}})]));
    }else{
      var f=mint.el('div',{style:'display:flex;flex-direction:column;gap:10px;max-width:360px'});
      f.appendChild(mint.el('h2',{text:isReg?'アカウントを作成':'ログイン'}));
      if(isReg)f.appendChild(inp('aName','text','名前'));
      f.appendChild(inp('aEmail','email','メールアドレス'));f.appendChild(inp('aPass','password','パスワード'));
      if(d.error)f.appendChild(mint.el('div',{class:'small',style:'color:var(--red)',text:d.error}));
      f.appendChild(mint.el('div',{class:'row'},[mint.el('button',{class:'btn primary',text:isReg?'作成':'ログイン',onclick:submit}),mint.el('button',{class:'btn ghost',text:isReg?'ログインへ':'新規作成へ',onclick:function(){isReg=!isReg;draw(last)}})]));
      auth.appendChild(f);
    }
    wrap.hidden=false;
    vl.textContent='';
    var v=d.vault||[];
    if(!v.length)vl.appendChild(mint.el('div',{class:'empty',text:'保存されたパスワードはありません'}));
    v.forEach(function(e){
      var pw=mint.el('span',{class:'s',text:'••••••••'});shown[e.index]=pw;
      vl.appendChild(mint.el('div',{class:'item'},[mint.fav(e.site,e.site),mint.el('div',{class:'grow'},[mint.el('div',{class:'t ellipsis',text:e.site}),mint.el('div',{class:'s ellipsis',text:(e.username||'(ユーザー名なし)')+(e.updated?'  ·  '+e.updated:'')})]),pw,
        mint.el('button',{class:'btn small',text:'表示',onclick:function(ev){if(pw.textContent!=='••••••••'){pw.textContent='••••••••';ev.target.textContent='表示';return}pw.btn=ev.target;mint.send('revealPassword',{index:e.index,mode:'show'})}}),
        mint.el('button',{class:'btn small',text:'コピー',onclick:function(){mint.send('revealPassword',{index:e.index,site:e.site,username:e.username,mode:'copy'})}}),
        mint.el('button',{class:'btn small danger',text:'削除',onclick:function(){if(confirm(e.site+' のパスワードを削除しますか？'))mint.send('deleteVault',{index:e.index,site:e.site,username:e.username})}})]));
    });
    var p=document.getElementById('pwInfo');if(p)p.textContent=d.savePasswords?'パスワードの保存を確認する: オン':'パスワードの保存を確認する: オフ(設定で変更できます)';
  }
  function submit(){
    var g=function(id){return document.getElementById(id)};
    if(isReg)mint.send('registerAccount',{name:g('aName').value,email:g('aEmail').value,password:g('aPass').value});
    else mint.send('loginAccount',{email:g('aEmail').value,password:g('aPass').value});
  }
  document.getElementById('vAdd').addEventListener('click',function(){
    var s=vSite.value.trim();if(!s)return;
    mint.send('addVault',{site:s,username:vUser.value,password:vPass.value});vSite.value=vUser.value=vPass.value='';
  });
  mint.on('passwordRevealed',function(d){var n=shown[d.index];if(n){n.textContent=d.password;if(n.btn)n.btn.textContent='隠す';setTimeout(function(){if(n.textContent===d.password){n.textContent='••••••••';if(n.btn)n.btn.textContent='表示'}},15000)}});
  mint.on('accountData',draw);mint.send('getAccountData');
})();
