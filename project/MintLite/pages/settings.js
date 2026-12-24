(function(){
  var el=mint.el,$=function(i){return document.getElementById(i)};
  var S={},info={},cur=location.hash.replace('#','')||'general';
  var PRESETS=[['Google','https://www.google.com/search?q={0}'],['Bing','https://www.bing.com/search?q={0}'],['DuckDuckGo','https://duckduckgo.com/?q={0}'],['Yahoo! JAPAN','https://search.yahoo.co.jp/search?p={0}'],['Brave Search','https://search.brave.com/search?q={0}']];
  var LANGS=[['ja','日本語'],['en','English'],['zh-CN','简体中文'],['zh-TW','繁體中文'],['ko','한국어'],['es','Español'],['fr','Français'],['de','Deutsch'],['pt','Português'],['ru','Русский']];
  var stor=null,catalog=null,storReq=false,win=null,winReq=false;

  function save(k,v){var o={};o[k]=v;mint.send('saveSettings',o);S[k]=v}
  function sw(k,after){var cb=el('input',{type:'checkbox'});cb.checked=!!S[k];cb.addEventListener('change',function(){save(k,cb.checked);if(after)after(cb.checked)});return el('label',{class:'switch'},[cb,el('span')])}
  function sel(k,opts,after){var s=el('select');opts.forEach(function(o){var op=el('option',{value:o[0],text:o[1]});s.appendChild(op)});s.value=S[k];s.addEventListener('change',function(){save(k,s.value);if(after)after(s.value)});return s}
  function num(k,min,max,unit){var i=el('input',{type:'number',class:'num',min:min,max:max,step:'1'});i.value=S[k];i.addEventListener('change',function(){var v=parseInt(i.value,10);if(isNaN(v))v=min;v=Math.max(min,Math.min(max,v));i.value=v;save(k,v)});return el('span',{class:'row'},[i,unit?el('span',{class:'muted',text:unit}):null])}
  function txt(k,ph,cls){var i=el('input',{type:'text',placeholder:ph||'',class:cls||''});i.value=S[k]||'';i.addEventListener('change',function(){save(k,i.value.trim())});return i}
  function set(label,desc,ctl,col){return el('div',{class:'set'+(col?' col':''),'data-s':(label+' '+(desc||'')).toLowerCase()},[el('div',{class:'lb'},[el('div',{text:label}),desc?el('div',{class:'d',text:desc}):null]),ctl?el('div',{class:'ct'},Array.isArray(ctl)?ctl:[ctl]):null])}
  function grp(rows){return el('div',{class:'grp'},rows.filter(Boolean))}
  function sec(title,rows){return el('div',{class:'sec'},[title?el('h3',{text:title}):null,grp(rows)])}
  function btn(t,cmd,extra,cls){return el('button',{class:'btn small '+(cls||''),text:t,onclick:function(){mint.send(cmd,extra)}})}

  var PAGES=[
    ['general','一般',function(){return[
      sec('起動',[set('前回のタブを復元する','起動時に閉じたときのタブを開きます',sw('Restore')),set('縦型タブ','タブを左側に縦に並べます',sw('VerticalTabs')),set('縦型タブを細く畳む','アイコンだけの細い表示にします',sw('VerticalNarrow')),set('ブックマークバーを表示','Ctrl+Shift+B でも切り替えられます',sw('ShowBookmarksBar')),set('ホームボタンを表示','Alt+Home でも開けます',sw('ShowHomeButton'))]),
      sec('終了時',[set('終了時に履歴とキャッシュを消す',null,sw('ClearOnExit')),set('消さないサイト(許可リスト)','カンマ区切り。現在は履歴・キャッシュの消去にのみ使われます',txt('ClearWhitelist','example.com, example.org','wide'))]),
      sec('データ',[set('閲覧データを今すぐ消去','履歴・Cookie・キャッシュを消します',btn('消去する…','clearData',null,'danger'))])]}],
    ['appearance','外観',function(){
      var box=el('div',{class:'themes'});
      [['system','システムに合わせる','s'],['light','ライト','l'],['dark','ダーク','d']].forEach(function(t){
        box.appendChild(el('div',{class:'tcard'+(S.ThemeMode===t[0]?' on':''),onclick:function(){save('ThemeMode',t[0]);render()}},[el('div',{class:'pv '+t[2]}),el('div',{text:t[1]})]));
      });
      return[sec('テーマ',[el('div',{class:'set col','data-s':'テーマ ダークモード ライト'},[box])]),
        sec('動き',[set('アニメーション','Windows の視覚効果がオフのときや、リモートデスクトップでは動きません',sw('Animations'))]),
        sec('新しいタブの背景',[
          set('PCの画像を背景にする',S.NewTabBackground?'画像を使っています':'背景なし',[btn('画像を選ぶ','chooseBackground'),btn('背景なしに戻す','clearBackground')]),
          set('背景の暗さ','文字が読みにくいときは大きくします',num('BackgroundDim',0,80,'%'))]),
        sec('フォント',[set('丸ゴシック(Zen Maru Gothic)','ブラウザ画面と内部ページで使用しています(SIL OFL)',null)])]}],
    ['newtab','新しいタブ',function(){
      var mode=sel('NewTabMode',[['mint','Tsubame 新しいタブ(天気・タスク・メモ)'],['custom','指定したURL'],['blank','空白ページ']],function(){render()});
      var url=el('input',{type:'text',class:'wide',placeholder:S.defaults?S.defaults.newTab:''}),hint=el('div',{class:'hint'});
      url.value=S.NewTabUrl||'';
      function valid(u){try{var x=new URL(u);return x.protocol==='http:'||x.protocol==='https:'}catch(e){return false}}
      url.addEventListener('change',function(){var v=url.value.trim();if(!v){url.classList.remove('bad');hint.textContent='空欄は使えません。Tsubame標準を使います。';hint.className='hint';url.value=defs.newTab;save('NewTabUrl',defs.newTab);return}if(!valid(v)){url.classList.add('bad');hint.textContent='http:// または https:// で始まるURLを入力してください(保存していません)';hint.className='hint err';return}url.classList.remove('bad');hint.textContent='';save('NewTabUrl',v)});
      var rows=[set('新しいタブに表示する内容',null,mode)];
      if(S.NewTabMode==='custom')rows.push(set('指定URL','空欄にするとエラーの原因になるため、標準に戻ります',[url,hint],true));
      return[sec(null,rows),sec('ヒント',[set('カスタマイズ','新しいタブの右上「カスタマイズ」で、天気・ミニタスク・メモ・クイックアクセスの表示を切り替えられます',null)])]}],
    ['windows','Windows',function(){
      if(!win){if(!winReq){winReq=true;mint.send('getWindowsState')}return[sec(null,[set('読み込み中…',null,null)])]}
      var cb=el('input',{type:'checkbox'});cb.checked=!!win.startup;
      cb.addEventListener('change',function(){mint.send('setStartup',{on:cb.checked})});
      return[sec('起動',[set('Windows の起動時に Tsubame を開く',win.startupBlocked?'タスク マネージャーの「スタートアップ アプリ」で無効にされています。ここでオフ→オンにすると戻ります':'サインインしたときに自動で開きます',el('label',{class:'switch'},[cb,el('span')]))]),
        sec('標準のブラウザ',[set(win.isDefault?'Tsubame は標準のブラウザです':'標準のブラウザに設定する','Windows の設定が開きます。そこで「既定値に設定」を押してください(Windows の仕様で、アプリからは切り替えられません)',btn('設定を開く','registerBrowser')),
          win.registered?set('登録を解除','標準ブラウザの候補から Tsubame を外します',btn('解除','unregisterBrowser')):null])]}],
    ['search','検索',function(){
      var cur=PRESETS.filter(function(p){return p[1]===S.Search})[0];
      var sp=el('select');PRESETS.forEach(function(p){sp.appendChild(el('option',{value:p[1],text:p[0]}))});sp.appendChild(el('option',{value:'__c',text:'カスタム'}));
      sp.value=cur?cur[1]:'__c';
      var ci=el('input',{type:'text',class:'wide',placeholder:'https://example.com/search?q={0}'}),hint=el('div',{class:'hint',text:'{0} が検索語に置き換わります'});
      ci.value=cur?'':S.Search;
      function showC(){ci.parentNode&&(ci.style.display=sp.value==='__c'?'':'none');hint.style.display=ci.style.display}
      sp.addEventListener('change',function(){if(sp.value!=='__c'){save('Search',sp.value);ci.value='';hint.className='hint';hint.textContent='{0} が検索語に置き換わります'}showC()});
      ci.addEventListener('change',function(){var v=ci.value.trim();
        if(!v||v.indexOf('{0}')<0||!/^https?:\/\//i.test(v)){ci.classList.add('bad');hint.className='hint err';hint.textContent=!v?'空欄は使えません(保存していません)':'「{0}」を含む http(s):// のURLにしてください(保存していません)';return}
        ci.classList.remove('bad');hint.className='hint';hint.textContent='保存しました';save('Search',v)});
      var cbox=el('div',{style:'display:flex;flex-direction:column;gap:6px;align-items:flex-end'},[ci,hint]);
      var wrap=el('div',{class:'ct'},[sp]);
      var r1=el('div',{class:'set','data-s':'検索エンジン'},[el('div',{class:'lb'},[el('div',{text:'検索エンジン'}),el('div',{class:'d',text:'アドレスバーと新しいタブの検索に使います'})]),wrap]);
      var r2=el('div',{class:'set','data-s':'カスタム検索URL'},[el('div',{class:'lb'},[el('div',{text:'カスタム検索URL'}),el('div',{class:'d',text:'空欄にはできません。無効な値は保存されず、標準のGoogleに戻ります'})]),el('div',{class:'ct'},[cbox])]);
      setTimeout(showC,0);
      return[sec(null,[r1,r2]),
        sec('候補',[set('Googleの検索候補を表示','入力中に検索語の候補を取得します(入力した文字がGoogleに送られます)',sw('SuggestGoogle'))]),
        sec('キーワード',[set('アドレスバーのキーワード','「yt 猫」「w 東京」「gh mint」「map 駅」「img 猫」「tr hello」のように、先頭の語で検索先を切り替えられます',null)]),
        sec('初期化',[set('検索と新しいタブを初期値に戻す','Google検索 / Tsubame新しいタブに戻します',btn('初期値に戻す','resetSearch'))])]}],
    ['privacy','プライバシー',function(){
      var perms=(info.permissions||[]);
      var plist=perms.length?perms.map(function(p){return el('div',{class:'set'},[el('div',{class:'lb',text:p.Origin+' ('+p.Kind+')'}),el('span',{class:'badge',text:p.Allow?'許可':'ブロック'})])}):[el('div',{class:'set'},[el('div',{class:'lb muted',text:'保存されたサイト権限はありません'})])];
      return[sec('トラッキング',[set('トラッキング防止の強さ','サイトごとのトラッカーを抑えます',sel('TrackingLevel',[['basic','基本'],['balanced','バランス(推奨)'],['strict','厳格(表示崩れの可能性)']])),set('URLの追跡パラメータを削除','utm_ や fbclid などを取り除きます',sw('StripTracking'))]),
        sec('パスワード',[set('パスワードの保存を確認する','ログインフォームを送信したときに「保存しますか？」と聞きます(この端末で暗号化)',sw('SavePasswords')),set('パスワードを自動入力する','入力欄をクリックしたときに保存済みの情報を入れます',sw('AutoFillPasswords')),set('保存しないサイト','カンマ区切り。「このサイトでは保存しない」を選ぶと追加されます',txt('NeverSaveSites','example.com, example.org','wide')),set('保存したパスワードを管理','表示・コピー・削除ができます',btn('開く','navigate',{query:'mint://passwords'}))]),
        sec('サイト権限',plist.concat([set('保存した権限を消す','通知は既定でブロック、カメラ・マイク・位置情報は確認して記録します',btn('すべて消去','clearPermissions',null,'danger'))]))]}],
    ['adblock','広告ブロック',function(){return[
      sec(null,[set('広告・トラッカーをブロック','ブロックリスト '+(info.blockCount||0)+' 件を使用中',sw('Block')),set('ページ内の広告枠も隠す','ブロックされなかった広告の枠を非表示にします',sw('CosmeticBlock'))]),
      sec('ブロックリスト',[set('自分のブロックリスト','blocklist.txt をメモ帳で編集できます',[btn('編集','openBlocklist'),btn('再読み込み','reloadBlocker')])])]}],
    ['perf','パフォーマンス',function(){return[
      sec('メモリ',[set('メモリの目標','超えると、古い裏のタブから眠らせます(固定・再生中・入力中は残す)。表示中の動画やページは止めないため、目標を超えることもあります。0で無効',num('MemoryTargetMb',0,8000,'MB')),
        set('YouTube の画質の上限','標準は制限なし(4Kも選べます)。上限を付けるとメモリと通信が減ります(ページを開き直すと反映)',sel('VideoQuality',[['auto','制限しない(標準)'],['1080','1080p'],['720','720p'],['480','480p(最も軽い)']])),
        set('いまの使用メモリ','タスクマネージャーの「メモリ」に近い値',[el('b',{text:(info.memMb||0)+' MB'}),btn('未使用メモリを解放','trimMemory')])]),
      sec('バックグラウンドのタブ',[
        set('使っていないタブを一時停止','CPUを使わない状態にします',num('SuspendSeconds',5,3600,'秒後')),
        set('さらに放置したタブをスリープ','タブのメモリを解放します(選ぶと再読み込み)。入力中の内容があるタブは残します',[sw('Sleep'),num('SleepMinutes',1,720,'分後')]),
        set('音や動画の再生中はスリープ・停止しない','音が出ているタブ(ミュートしたタブも含む)は止めません。音のない動画は対象外です',sw('KeepMediaAlive'))]),
      sec('メモリを低く保つ',[
        set('メモリ維持','PCのメモリが少なくなったときに、裏のタブを早めに停止します。標準: 使用率90%以上 / 強力: 75%以上',sel('MemoryKeeper',[['off','オフ'],['standard','標準(推奨)'],['strong','強力']])),
        set('裏で音楽を流しているときは最軽量にする','音が出ていて別の作業中のときは、他のタブを停止し、優先度を下げます',sw('MusicMode'))]),
      sec('エンジン',[
        set('表示の速さを優先','別のサイトへ移る時の準備を先にしておき、リンクにマウスを乗せると接続を始めます。使うメモリは少し増えます(再起動で反映)',sw('FastLoad')),
        set('超軽量モード','同じサイトは1つのプロセスにまとめます。「表示の速さを優先」がオフの時は予備の描画プロセスも持ちません(再起動で反映)',sw('LightMode')),
        set('読み込んだままにするタブの上限','超えた分は古い順にスリープします。0は制限なし。スリープすると入力中の内容は消えます',num('MaxLiveTabs',0,50,'個')),
        set('描画プロセスの上限','小さいほど省メモリ、大きいほど安定(再起動で反映)',num('RendererLimit',1,8,'個')),
        set('ハードウェアアクセラレーション','オフにするとGPU不具合を避けられます(再起動で反映)',sw('HardwareAccel')),
        set('リンクにマウスを乗せて先読み','速くなりますが通信とメモリが増えます',sw('HoverPrefetch'))])]}],
    ['controls','操作',function(){
      var rows=[['新しいタブ / 閉じる','Ctrl+T / Ctrl+W'],['閉じたタブを開く','Ctrl+Shift+T'],['アドレスバー','Ctrl+L / F6'],['タブを検索','Ctrl+Shift+A'],['ページを保存 / ファイルを開く','Ctrl+S / Ctrl+O'],['ホーム','Alt+Home'],['検索する(アドレスバー)','Ctrl+E / Ctrl+K'],['履歴 / ダウンロード','Ctrl+H / Ctrl+J'],['ソースを表示','Ctrl+U'],['ブックマーク マネージャー','Ctrl+Shift+O'],['タブを左右に移動','Ctrl+Shift+PageUp / PageDown'],['タスクマネージャー','Shift+Esc'],['全画面表示','F11'],['ズーム','Ctrl + / Ctrl - / Ctrl 0'],['設定','Ctrl+,'],['開発者ツール','F12']];
      var t=el('table',{class:'k'});rows.forEach(function(r){t.appendChild(el('tr',{'data-s':(r[0]+r[1]).toLowerCase()},[el('td',{text:r[0]}),el('td',{},[el('span',{class:'kbd',text:r[1]})])]))});
      return[sec('マウス',[set('マウスジェスチャー','右ボタンを押しながら ← 戻る / → 進む / ↑ 先頭 / ↓ 末尾 / ↓→ 閉じる / ↑↓ 更新',sw('MouseGestures'))]),sec('キーボードショートカット',[t])]}],
    ['translate','翻訳',function(){return[
      sec(null,[set('翻訳先の言語','アドレスバー横の「翻訳」ボタンで使います(再起動で完全に反映)',sel('TranslateLang',LANGS)),set('外国語のページを自動で翻訳','ページの言語が翻訳先と違うときに自動で翻訳します',sw('AutoTranslate'))]),
      sec('ヒント',[set('選択範囲だけ翻訳','文字を選んで右クリック →「選択範囲をGoogle翻訳で開く」',null)])]}],
    ['downloads','ダウンロード',function(){return[
      sec(null,[set('保存先フォルダ',(S.DownloadDir||'既定のフォルダ(変更前と同じ)'),[btn('変更…','chooseDownloadDir'),S.DownloadDir?btn('初期値に戻す','resetDownloadDir'):null]),set('ダウンロード前に保存場所を確認',null,sw('AskDownload')),set('ダウンロード一覧を開く','Ctrl+J',btn('開く','navigate',{query:'mint://downloads'}))])]}],
    ['storage','ストレージ',function(){
      if(!stor&&!storReq){storReq=true;mint.send('getStorageInfo')}
      var st=stor||{};
      return[sec('データの保存場所',[
        set('保存先',(st.dir||'読み込み中…')+(st.mb!=null?'  ·  使用量 '+st.mb+' MB':''),[btn('変更…','chooseDataDir'),(st.dir&&st.defaultDir&&st.dir!==st.defaultDir)?btn('既定の場所に戻す','resetDataDir'):null]),
        set('補足','設定・履歴・ブックマーク・パスワード・ブラウザのプロファイルが入っています。移動は再起動時に行い、キャッシュは移さず作り直します',null)]),
        sec('容量を抑える',[
        set('キャッシュの上限','小さいほど容量を節約できます(再起動で反映)',num('CacheMb',16,1024,'MB')),
        set('キャッシュを今すぐ消す','ログイン状態や履歴は消えません',btn('消去','clearCache',null,'danger'))])]}],
    ['plugins','プラグイン',function(){
      var pl=info.plugins||[];
      var rows=[],pages=[];
      pl.forEach(function(p){
        var cb=el('input',{type:'checkbox'});cb.checked=!!p.enabled&&!p.needsApproval;
        cb.addEventListener('change',function(){mint.send('togglePlugin',{id:p.id,enabled:cb.checked})});
        var desc=(p.description||'')+(p.needsApproval?' 【未許可: スイッチを入れると権限を確認します】':'')+(p.error?' 【エラー: '+p.error+'】':'');
        var open=p.hasPage&&p.enabled&&!p.needsApproval?el('button',{class:'btn small',text:'設定を開く',onclick:function(){mint.send('openPluginPage',{id:p.id})}}):null;
        rows.push(set(p.name+'  v'+p.version,desc,[open,el('button',{class:'btn small danger',text:'削除',onclick:function(){mint.send('removePlugin',{id:p.id})}}),el('label',{class:'switch'},[cb,el('span')])]));
        if(p.api&&p.settings&&p.settings.length)pages.push(pluginSettings(p));
      });
      if(!rows.length)rows=[el('div',{class:'set'},[el('div',{class:'lb muted',text:'プラグインはまだありません'})])];
      var cat=[set('公式プラグインの配布一覧','MintServer-Lab で公開しているプラグインを追加できます(追加した直後は無効です)',btn(catalog?'再取得':'一覧を取得','getCatalog'))];
      if(catalog){
        if(catalog.error)cat.push(set(catalog.error,null,null));
        else if(!catalog.items.length)cat.push(set('公開中のプラグインはありません',null,null));
        catalog.items.forEach(function(c){
          var same=c.installed===c.version;
          var b=same?el('span',{class:'badge',text:'追加済み'}):el('button',{class:'btn small primary',text:c.installed?'v'+c.version+' に更新':'追加',onclick:function(){mint.send('installPlugin',{id:c.id})}});
          cat.push(set(c.name+'  v'+c.version,c.description,b));
        });
      }
      return[sec('インストール済み',rows),sec('配布一覧',cat)].concat(pages,[sec('管理',[set('プラグインを作る','JS/CSSを好きなサイトに差し込めます。サンプルを作って編集できます',[btn('サンプル作成','createSamplePlugin'),btn('フォルダを開く','openPluginsDir'),btn('再読み込み','reloadPlugins')]),set('Chrome拡張(実験的)','拡張機能フォルダを展開して plugins フォルダに置く方式(対応は限定的)',null),set('プラグイン開発者モード','ログ・権限・検査などの開発者向け画面を使います(Ctrl+Shift+D)',[sw('DevMode',render),S.DevMode?btn('開く','navigate',{query:'https://mint.example/dev.html'}):null])])])}],
    ['update','アップデートと通知',function(){
      var wb=el('input',{type:'text',class:'wide',placeholder:'https://discord.com/api/webhooks/...'});
      return[sec('アプリの更新',[
        set('現在のバージョン','v'+(info.version||'?')+(S.LastUpdateCheck?'  ·  最終確認 '+S.LastUpdateCheck:''),[btn('更新を確認','checkUpdateNow'),btn('最新版をインストール','installUpdate','primary')]),
        set('起動時に更新を確認','新しいバージョンがあれば知らせます(インストールは確認後)',sw('CheckUpdates')),
        set('更新の確認先','MintServer-Lab の GitHub Releases(固定。変更できません)',null),
        tokenRow()]),
      sec('Discord通知',[
        set('Webhook','新しいバージョンを見つけたとき Discord に通知します。'+(info.webhookSet?'設定済み(この端末で暗号化して保存)':'未設定'),null),
        el('div',{class:'set col','data-s':'webhook discord'},[el('div',{class:'ct'},[wb,btn('保存','x'),btn('テスト送信','x'),btn('削除','x','','danger')])])])]}],
    ['advanced','詳細設定',function(){return[
      sec('内部ページ',[set('ページのソースを編集','更新時は編集内容が .bak として残ります',[btn('newtab.html','editPage',{page:'newtab.html'}),btn('settings.html','editPage',{page:'settings.html'}),btn('mint.css','editPage',{page:'mint.css'})])]),
      sec('リセット',[set('検索と新しいタブを初期化',null,btn('初期値に戻す','resetSearch'))])]}],
    ['about','Tsubame について',function(){return[
      sec(null,[set('バージョン','v'+(info.version||'?'),null),set('エンジン','Microsoft Edge WebView2(Chromium)',null),set('データの保存先','%AppData%\\MintLite',null),set('フォント','Zen Maru Gothic (SIL Open Font License 1.1)',null)])]}]
  ];

  function render(){
    var nav=$('nav'),main=$('main');nav.textContent='';main.textContent='';
    PAGES.forEach(function(p){nav.appendChild(el('button',{class:p[0]===cur?'on':'',text:p[1],onclick:function(){cur=p[0];location.hash=cur;$('find').value='';render()}}))});
    var q=$('find').value.trim().toLowerCase();
    if(q){
      main.appendChild(el('h2',{text:'「'+$('find').value.trim()+'」の検索結果'}));var n=0;
      PAGES.forEach(function(p){var holder=el('div');holder.appendChild(el('div',{}, p[2]()));
        var hits=[];holder.querySelectorAll('[data-s]').forEach(function(r){if(r.getAttribute('data-s').indexOf(q)>=0)hits.push(r)});
        if(hits.length){main.appendChild(el('h3',{class:'muted small',text:p[1]}));var g=el('div',{class:'grp'});hits.forEach(function(h){g.appendChild(h);n++});main.appendChild(g)}});
      if(!n)main.appendChild(el('div',{class:'muted',text:'一致する設定がありません'}));
      return;
    }
    var page=PAGES.filter(function(p){return p[0]===cur})[0]||PAGES[0];
    main.appendChild(el('h2',{text:page[1]}));
    page[2]().forEach(function(x){main.appendChild(x)});
    bindWebhook();
  }
  function pluginSettings(p){
    var rows=p.settings.map(function(d){
      var v=p.values[d.key],c,off=!p.enabled||p.needsApproval;
      function put(x){p.values[d.key]=x;mint.send('setPluginSetting',{id:p.id,key:d.key,value:x})}
      if(d.type==='button')c=el('button',{class:'btn small',text:d.label,onclick:function(){mint.send('pluginButton',{id:p.id,key:d.key})}});
      else if(d.type==='toggle'){var cb=el('input',{type:'checkbox'});cb.checked=!!v;cb.addEventListener('change',function(){put(cb.checked)});c=el('label',{class:'switch'},[cb,el('span')]);if(off)cb.disabled=true}
      else if(d.type==='select'){c=el('select');(d.options||[]).forEach(function(o){var val=o&&o.value!==undefined?o.value:o;c.appendChild(el('option',{value:val,text:o&&o.label||val}))});c.value=v;c.addEventListener('change',function(){put(c.value)})}
      else{c=el('input',{type:d.type==='number'?'number':'text',class:d.type==='number'?'num':''});c.value=v==null?'':v;c.addEventListener('change',function(){if(d.type==='number'){var n=parseFloat(c.value);if(isNaN(n))n=d['default']||0;n=Math.max(d.min,Math.min(d.max,n));c.value=n;put(n)}else put(c.value)})}
      if(off&&d.type!=='toggle')c.disabled=true;
      return set(d.label||d.key,d.description,c);
    });
    rows.push(set('設定を初期値に戻す',null,el('button',{class:'btn small',text:'リセット',onclick:function(){mint.send('resetPluginSettings',{id:p.id})}})));
    return sec(p.name+' の設定 (v'+p.version+')',rows);
  }
  var defs={search:'https://www.google.com/search?q={0}',newTab:'https://mint.example/newtab.html'};
  function tokenRow(){
    var t=el('input',{type:'password',class:'wide',placeholder:info.tokenSet?'設定済み(変更する場合のみ入力)':'github_pat_...(非公開リポジトリのときだけ)'});
    return set('GitHubトークン(任意)','通常は不要です(確認先は公開リポジトリ)。読み取り専用(Contents: Read)のトークン推奨。この端末で暗号化して保存します',[t,
      el('button',{class:'btn small',text:'保存',onclick:function(){var v=t.value.trim();if(!v)return;mint.send('saveSettings',{GitHubToken:v});t.value='';info.tokenSet=true;setTimeout(render,200)}}),
      info.tokenSet?el('button',{class:'btn small danger',text:'削除',onclick:function(){mint.send('saveSettings',{clearToken:true});info.tokenSet=false;setTimeout(render,200)}}):null]);
  }
  function bindWebhook(){
    if(cur!=='update')return;
    var box=document.querySelector('[data-s="webhook discord"]');if(!box)return;
    var b=box.querySelectorAll('button'),inp=box.querySelector('input');
    b[0].onclick=function(){var v=inp.value.trim();if(!/^https:\/\//i.test(v)){mint.toast('https:// で始まるURLを入力してください');return}mint.send('saveSettings',{DiscordWebhook:v});inp.value='';info.webhookSet=true;setTimeout(render,200)};
    b[1].onclick=function(){var v=inp.value.trim();mint.send('testWebhook',v?{url:v}:{})};
    b[2].onclick=function(){mint.send('saveSettings',{clearWebhook:true});info.webhookSet=false;setTimeout(render,200)};
  }
  mint.on('settingsData',function(d){S=d.settings||{};info=d;if(d.defaults)defs=d.defaults;S.defaults=d.defaults;render()});
  mint.on('catalogData',function(d){catalog=d;if(cur==='plugins')render()});
  mint.on('storageInfo',function(d){stor=d;storReq=false;if(cur==='storage')render()});
  mint.on('windowsState',function(d){win=d;winReq=false;if(cur==='windows')render()});
  mint.on('saved',function(d){mint.toast(d.restart?'保存しました(一部は再起動後に反映されます)':'保存しました');(d.warnings||[]).forEach(function(w,i){setTimeout(function(){mint.toast(w)},1800*(i+1))})});
  $('find').addEventListener('input',mint.debounce(render,120));
  mint.send('getSettings');
})();
