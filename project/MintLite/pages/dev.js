(function(){
  var el=mint.el,D=null,view='dash',sel=null,filter={plugin:'',level:'',q:''},results={};
  var VIEWS=[['dash','ダッシュボード'],['plugins','プラグイン'],['logs','ログ'],['events','イベント'],['api','API一覧']];
  var API=[
    ['settings.get / set / reset / onChanged / registerPage','なし',1,"await mint.settings.get('key')"],
    ['storage.local.get / set / remove / clear / getBytesInUse','storage',1,"await mint.storage.local.set({count:1})"],
    ['tabs.getCurrent','なし(URLは tabs)',1,"await mint.tabs.getCurrent()"],
    ['tabs.query / get / create / update / reload / remove / activate','tabs',1,"await mint.tabs.create({url:'https://example.com/'})"],
    ['events.onTabCreated / onTabUpdated / onTabRemoved / onNavigation','なし(他のタブは tabs)',1,"mint.events.onTabUpdated(function(e){})"],
    ['events.onPageReady / onUrlChanged / onVisibilityChanged / onWindowStateChanged / onBeforeClose','なし',1,"mint.events.onUrlChanged(function(e){})"],
    ['runtime.sendMessage / onMessage / onStartup / onSuspend / onResume','なし',1,"await mint.runtime.sendMessage({type:'x'})"],
    ['alarms.create / clear / onAlarm','alarms',1,"await mint.alarms.create('a',{periodInMinutes:5})"],
    ['notifications.show / update / clear / onClicked','notifications',1,"await mint.notifications.show({message:'こんにちは'})"],
    ['permissions.contains','なし',1,"await mint.permissions.contains('tabs')"],
    ['debug.log / warn / error / getLogs / clearLogs','なし',1,"mint.debug.log('ok')"],
    ['plugin.getManifest / getVersion / onLoad / onUnload','なし',1,"await mint.plugin.getVersion()"],
    ['ui / media / contextMenus / commands / network / downloads / bookmarks / history','-',0,''],
    ['tabs.keepAlive / setPriority, permissions.request / remove, plugin.getState','-',0,'']];
  function send(c,x){mint.send(c,x)}
  function btn(t,f,cls){return el('button',{class:'btn small '+(cls||''),text:t,onclick:f})}
  function row(a,b,ctl){return el('div',{class:'set'},[el('div',{class:'lb'},[el('div',{text:a}),b?el('div',{class:'d',text:b}):null]),ctl?el('div',{class:'ct'},Array.isArray(ctl)?ctl:[ctl]):null])}
  function sec(t,rows){return el('div',{class:'sec'},[t?el('h3',{text:t}):null,el('div',{class:'grp'},rows.length?rows:[row('ありません')])])}
  function logRow(l){return row(l.time+'  '+l.level+'  '+(l.plugin||'-'),[l.action,l.code,l.message].filter(Boolean).join(' · '))}
  function options(list,value,on){var s=el('select');list.forEach(function(o){s.appendChild(el('option',{value:o[0],text:o[1]}))});s.value=value;s.addEventListener('change',function(){on(s.value)});return s}

  var draw={
    dash:function(){
      var p=D.plugins,n=function(f){return p.filter(f).length};
      return[sec('概要',[
        row('アプリ','v'+D.app+' · プラグインAPI v'+D.api),
        row('プラグイン','インストール '+p.length+' · 有効 '+n(function(x){return x.enabled})+' · 無効 '+n(function(x){return!x.enabled})+' · 未許可 '+n(function(x){return x.needsApproval})+' · エラー '+n(function(x){return x.error||x.errors})),
        row('メモリ(Tsubame全体)','ワーキングセット '+D.memMb+' MB · プライベート '+D.privateMb+' MB · プロセス '+D.processes),
        row('プラグインごとのCPU・メモリ','WebView2 は分けて測れないため表示しません')]),
        sec('最近のエラー',D.logs.filter(function(l){return l.level==='ERROR'}).slice(0,5).map(logRow)),
        sec('アラーム',D.alarms.map(function(a){return row(a.plugin+' / '+a.name,'次回 '+a.at)})),
        sec('通知履歴',D.notices.map(function(x){return row(x.time+'  '+x.title,x.plugin+' · '+x.message)}))];
    },
    plugins:function(){
      var out=[sec('インストール済み',D.plugins.map(function(p){return row(p.name+'  v'+p.version,p.id+(p.api?' · API v'+p.apiVersion:' · 従来型'),btn(sel===p.id?'閉じる':'詳細',function(){sel=sel===p.id?null:p.id;render()}))}))];
      var p=D.plugins.filter(function(x){return x.id===sel})[0];
      if(!p)return out;
      var cb=el('input',{type:'checkbox'});cb.checked=p.enabled&&!p.needsApproval;cb.addEventListener('change',function(){send('togglePlugin',{id:p.id,enabled:cb.checked});setTimeout(load,300)});
      out.push(sec(p.name,[
        row('説明',p.description),row('作者 / ライセンス',(p.author||'-')+' / '+(p.license||'-')),
        row('適用URL',(p.matches||[]).join('  ')),row('JS / CSS / background',[(p.js||[]).join(' '),(p.css||[]).join(' '),p.background].filter(Boolean).join(' / ')),
        row('権限',(p.permissions.join(', ')||'なし')+' · 許可済み: '+(p.granted.join(', ')||'なし')),
        row('読み込み状態',(p.error||'正常')+' · 実行中のワールド '+p.contexts+' · スクリプト '+mint.bytes(p.scriptBytes)+' · 保存データ '+mint.bytes(p.storageBytes)+' · エラー '+p.errors),
        row('有効',null,el('label',{class:'switch'},[cb,el('span')])),
        row('操作',null,[btn('再読み込み',function(){send('reloadPlugins');setTimeout(load,300)}),btn('検査',function(){send('devValidate',{id:p.id})}),btn('バックアップ',function(){send('devBackup',{id:p.id})}),btn('復元',function(){send('devRestore',{id:p.id})})]),
        row('設定画面',null,btn('開く',function(){send('navigate',{query:'https://mint.example/settings.html#plugins'})}))]));
      if(results[p.id])out.push(sec('検査結果',results[p.id].map(function(r){return row((r.ok?'OK  ':'NG  ')+r.name,r.fix)})));
      out.push(sec('エラー履歴',D.logs.filter(function(l){return l.plugin===p.id&&l.level!=='INFO'}).map(logRow)));
      return out;
    },
    logs:function(){
      var q=el('input',{type:'text',placeholder:'キーワード'});q.value=filter.q;q.addEventListener('change',function(){filter.q=q.value;render()});
      var list=D.logs.filter(function(l){return(!filter.plugin||l.plugin===filter.plugin)&&(!filter.level||l.level===filter.level)&&(!filter.q||(l.message+l.action+l.code).indexOf(filter.q)>=0)});
      return[el('div',{class:'row'},[options([['','全プラグイン']].concat(D.plugins.map(function(p){return[p.id,p.name]})),filter.plugin,function(v){filter.plugin=v;render()}),
        options([['','全レベル'],['INFO','INFO'],['WARN','WARN'],['ERROR','ERROR']],filter.level,function(v){filter.level=v;render()}),q,
        btn('TXT出力',function(){send('devExport',{format:'txt'})}),btn('JSON出力',function(){send('devExport',{format:'json'})}),btn('消去',function(){send('devClearLogs')},'danger')]),
        sec('ログ(URLや長い英数字は伏せて記録)',list.slice(0,200).map(logRow))];
    },
    events:function(){
      return[sec('イベントモニター',[row(D.watching?'記録中':'停止中','オンの間だけ記録します(最大200件)',btn(D.watching?'停止':'開始',function(){send('devEvents',{on:!D.watching})}))]),
        sec('直近のイベント',D.events.map(function(e){return row(e.time+'  '+e.name,e.tab?'タブ '+e.tab:'')}))];
    },
    api:function(){
      return[sec('API',API.map(function(a){return row((a[2]?'':'【未実装】')+'mint.'+a[0],a[2]?'権限: '+a[1]+' · 例: '+a[3]:'呼ぶと NOT_IMPLEMENTED になります',a[3]?btn('例をコピー',function(){navigator.clipboard.writeText(a[3]).then(function(){mint.toast('コピーしました')},function(){mint.toast('コピーできません')})}):null)}))];
    }
  };
  function render(){
    var t=document.getElementById('tabs'),m=document.getElementById('main');t.textContent='';m.textContent='';
    VIEWS.forEach(function(v){t.appendChild(btn(v[1],function(){view=v[0];render()},view===v[0]?'primary':''))});
    if(!D){m.appendChild(el('div',{class:'muted',text:'読み込み中…(設定で開発者モードがオフの場合は表示されません)'}));return}
    draw[view]().forEach(function(x){m.appendChild(x)});
  }
  function load(){send('devData')}
  mint.on('devData',function(d){D=d;render()});
  mint.on('devValidation',function(d){results[d.id]=d.results;render()});
  document.getElementById('re').addEventListener('click',load);
  render();load();
})();
