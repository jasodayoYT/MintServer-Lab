(function(){
  var $=function(id){return document.getElementById(id)},el=mint.el;
  var ui={},stats={},bms=[];
  var DEF={pins:[],todos:[],notes:[{t:''}],noteIdx:0,weather:{city:'東京',lat:35.6895,lon:139.6917,mode:'city',detail:false},show:{quick:true,weather:true,todo:true,notes:true,stats:true}};
  function norm(){
    ui=ui&&typeof ui==='object'?ui:{};
    for(var k in DEF)if(ui[k]==null)ui[k]=JSON.parse(JSON.stringify(DEF[k]));
    for(var s in DEF.show)if(ui.show[s]==null)ui.show[s]=true;
    if(!ui.notes.length)ui.notes=[{t:''}];
    if(ui.noteIdx>=ui.notes.length)ui.noteIdx=0;
  }
  var save=mint.debounce(function(){mint.send('saveUi',{ui:ui})},500);
  function go(q){mint.send('navigate',{query:q})}

  /* ---------- 検索ボックス ---------- */
  var q=$('q'),sug=$('sug'),sel=-1,cur=[];
  function drawSug(){
    sug.textContent='';sel=-1;
    if(!cur.length){sug.hidden=true;return}
    cur.forEach(function(it,i){
      var li=el('li',{onmousedown:function(e){e.preventDefault();go(it.go)}},[it.tag?el('span',{class:'k',text:it.tag}):null,el('span',{text:it.text}),it.sub?el('span',{class:'u ellipsis',text:it.sub}):null]);
      sug.appendChild(li);
    });
    sug.hidden=false;
  }
  var ask=mint.debounce(function(){
    var s=q.value.trim();
    if(!s){cur=[];drawSug();return}
    mint.send('searchLocal',{query:s});mint.send('suggest',{q:s});
  },120);
  var lastLocal=[],lastWeb=[];
  function merge(){
    var s=q.value.trim();if(!s){cur=[];drawSug();return}
    cur=lastLocal.slice(0,3).map(function(h){return{text:h.Title||h.Url,sub:mint.host(h.Url),go:h.Url,tag:'履歴'}}).concat(lastWeb.slice(0,6).map(function(t){return{text:t,go:t}}));
    drawSug();
  }
  mint.on('searchLocalResults',function(d){lastLocal=d.items||[];merge()});
  mint.on('suggestResults',function(d){if(d.q===q.value.trim()){lastWeb=d.items||[];merge()}});
  q.addEventListener('input',function(){lastLocal=[];lastWeb=[];ask()});
  q.addEventListener('blur',function(){setTimeout(function(){sug.hidden=true},100)});
  q.addEventListener('keydown',function(e){
    var items=sug.children;
    if(e.key==='ArrowDown'&&items.length){e.preventDefault();sel=(sel+1)%items.length}
    else if(e.key==='ArrowUp'&&items.length){e.preventDefault();sel=(sel-1+items.length)%items.length}
    else if(e.key==='Enter'){var v=sel>=0&&cur[sel]?cur[sel].go:q.value.trim();if(v)go(v);return}
    else if(e.key==='Escape'){sug.hidden=true;return}
    else return;
    for(var i=0;i<items.length;i++)items[i].classList.toggle('sel',i===sel);
  });

  /* ---------- クイックアクセス ---------- */
  function fixUrl(u){u=(u||'').trim();if(!u)return '';if(!/^[a-z][a-z0-9+.\-]*:\/\//i.test(u))u='https://'+u;try{new URL(u);return u}catch(e){return ''}}
  function modal(title,body,acts){
    var m=$('mbox');m.textContent='';m.appendChild(el('h3',{text:title}));m.appendChild(body);
    m.appendChild(el('div',{class:'acts'},acts));$('modal').hidden=false;
  }
  function closeModal(){$('modal').hidden=true}
  $('modal').addEventListener('mousedown',function(e){if(e.target===$('modal'))closeModal()});
  function addPin(){
    var n=el('input',{type:'text',placeholder:'名前(省略可)'}),u=el('input',{type:'text',placeholder:'URL (例: example.com)'});
    var err=el('div',{class:'small',style:'color:var(--red)'});
    modal('ショートカットを追加',el('div',{style:'display:flex;flex-direction:column;gap:10px'},[n,u,err]),[
      el('button',{class:'btn',text:'キャンセル',onclick:closeModal}),
      el('button',{class:'btn primary',text:'追加',onclick:function(){var url=fixUrl(u.value);if(!url){err.textContent='URLを正しく入力してください';u.classList.add('bad');return}ui.pins.push({t:n.value.trim()||mint.host(url),u:url});save();closeModal();drawQuick()}})]);
    u.focus();
  }
  function drawQuick(){
    var box=$('quick');box.textContent='';box.hidden=!ui.show.quick;if(!ui.show.quick)return;
    var seen={};
    var list=ui.pins.map(function(p,i){seen[p.u]=1;return{t:p.t,u:p.u,pin:i}});
    bms.forEach(function(b){if(list.length<10&&b.Url&&!seen[b.Url]){seen[b.Url]=1;list.push({t:b.Title||mint.host(b.Url),u:b.Url,pin:-1})}});
    list.forEach(function(it){
      var a=el('a',{class:'tile',href:'#',onclick:function(e){e.preventDefault();go(it.u)}},[mint.fav(it.u,it.t),el('span',{class:'n ellipsis',text:it.t})]);
      if(it.pin>=0)a.appendChild(el('button',{class:'x',title:'削除',text:'✕',onclick:function(e){e.stopPropagation();e.preventDefault();ui.pins.splice(it.pin,1);save();drawQuick()}}));
      box.appendChild(a);
    });
    var add=el('a',{class:'tile add',href:'#',onclick:function(e){e.preventDefault();addPin()}},[el('span',{class:'fav',text:'+'}),el('span',{class:'n',text:'追加'})]);
    box.appendChild(add);
  }

  /* ---------- 天気 ---------- */
  var WX={0:['快晴','sun'],1:['晴れ','sun'],2:['一部曇り','pc'],3:['曇り','cloud'],45:['霧','fog'],48:['霧','fog'],51:['霧雨','rain'],53:['霧雨','rain'],55:['霧雨','rain'],56:['凍る霧雨','rain'],57:['凍る霧雨','rain'],61:['小雨','rain'],63:['雨','rain'],65:['大雨','rain'],66:['凍雨','rain'],67:['凍雨','rain'],71:['小雪','snow'],73:['雪','snow'],75:['大雪','snow'],77:['霧雪','snow'],80:['にわか雨','rain'],81:['にわか雨','rain'],82:['激しい雨','rain'],85:['にわか雪','snow'],86:['にわか雪','snow'],95:['雷雨','storm'],96:['雷雨','storm'],99:['雷雨','storm']};
  var CL='<path d="M14 36a8 8 0 0 1 0-16 11 11 0 0 1 20-2 9 9 0 0 1 1 18z" fill="#9aa0a6"/>';
  var ICON={
    sun:'<circle cx="24" cy="24" r="9" fill="#f9ab00"/><g stroke="#f9ab00" stroke-width="3" stroke-linecap="round"><path d="M24 5v5M24 38v5M5 24h5M38 24h5M10.6 10.6l3.5 3.5M33.9 33.9l3.5 3.5M10.6 37.4l3.5-3.5M33.9 14.1l3.5-3.5"/></g>',
    pc:'<circle cx="17" cy="16" r="7" fill="#f9ab00"/>'+CL.replace('M14 36','M16 40').replace(/a8 8/,'a8 8'),
    cloud:CL,fog:CL+'<g stroke="#9aa0a6" stroke-width="3" stroke-linecap="round"><path d="M10 41h28M14 46h20"/></g>',
    rain:CL.replace('M14 36','M14 32')+'<g stroke="#4285f4" stroke-width="3" stroke-linecap="round"><path d="M16 38l-2 6M24 38l-2 6M32 38l-2 6"/></g>',
    snow:CL.replace('M14 36','M14 32')+'<g fill="#8ab4f8"><circle cx="16" cy="40" r="2.2"/><circle cx="24" cy="43" r="2.2"/><circle cx="32" cy="40" r="2.2"/></g>',
    storm:CL.replace('M14 36','M14 32')+'<path d="M25 33l-6 9h5l-2 7 8-11h-5z" fill="#f9ab00"/>'
  };
  function icon(code){var k=(WX[code]||['','cloud'])[1];var w=document.createElement('span');w.innerHTML='<svg viewBox="0 0 48 52" xmlns="http://www.w3.org/2000/svg">'+ICON[k]+'</svg>';return w.firstChild}
  function label(code){return (WX[code]||['不明'])[0]}
  function wget(url){return fetch(url,{cache:'no-store'}).then(function(r){if(!r.ok)throw new Error(r.status);return r.json()})}
  var JP={'東京':[35.6895,139.6917],'大阪':[34.6937,135.5023],'名古屋':[35.1815,136.9066],'札幌':[43.0621,141.3544],'福岡':[33.5904,130.4017],'神戸':[34.6901,135.1956],'京都':[35.0116,135.7681],'横浜':[35.4437,139.638],'川崎':[35.5309,139.703],'さいたま':[35.8617,139.6455],'千葉':[35.6074,140.1065],'仙台':[38.2682,140.8694],'広島':[34.3853,132.4553],'北九州':[33.8834,130.8751],'新潟':[37.9162,139.0364],'静岡':[34.9769,138.3831],'浜松':[34.7108,137.7261],'熊本':[32.8032,130.7079],'岡山':[34.6551,133.9195],'鹿児島':[31.5966,130.5571],'那覇':[26.2124,127.6809],'金沢':[36.5613,136.6562],'長野':[36.6513,138.181],'奈良':[34.6851,135.805],'大津':[35.0045,135.8686],'和歌山':[34.2305,135.1708],'松山':[33.8416,132.7657],'高松':[34.3401,134.0434],'高知':[33.5597,133.5311],'徳島':[34.0658,134.5593],'松江':[35.4723,133.0505],'鳥取':[35.5011,134.2351],'山口':[34.1861,131.4714],'佐賀':[33.2494,130.2988],'長崎':[32.7503,129.8777],'大分':[33.2382,131.6126],'宮崎':[31.9111,131.4239],'福島':[37.7503,140.4676],'山形':[38.2405,140.3634],'秋田':[39.72,140.1024],'盛岡':[39.7036,141.1527],'青森':[40.8244,140.74],'水戸':[36.3418,140.4468],'宇都宮':[36.5551,139.8828],'前橋':[36.3895,139.0634],'甲府':[35.6642,138.5684],'津':[34.7303,136.5086],'岐阜':[35.4233,136.7607],'富山':[36.6953,137.2113],'福井':[36.0652,136.2216],'旭川':[43.7706,142.365],'北海道':[43.0621,141.3544],'沖縄':[26.2124,127.6809]};
  function geocode(name){
    var raw=name.trim(),base=raw.replace(/[都道府県市区町村]$/,'');
    if(JP[base])return Promise.resolve({name:base,lat:JP[base][0],lon:JP[base][1]});
    var names=[raw];if(base!==raw)names.push(base);if(/[\u3040-\u9fff]/.test(raw)&&base===raw)names.push(raw+'市');
    var langs=['ja','en'],tries=[];names.forEach(function(n){langs.forEach(function(l){tries.push([n,l])})});
    return tries.reduce(function(p,t){return p.then(function(found){
      if(found)return found;
      return wget('https://geocoding-api.open-meteo.com/v1/search?count=1&language='+t[1]+'&name='+encodeURIComponent(t[0])).then(function(r){return r.results&&r.results.length?{name:r.results[0].name,lat:r.results[0].latitude,lon:r.results[0].longitude}:null}).catch(function(){return null});
    })},Promise.resolve(null));
  }
  function setWeather(w){ui.weather=Object.assign({detail:ui.weather&&ui.weather.detail},w);save();loadWeather()}
  function useGps(done){
    if(!navigator.geolocation){done('この環境では位置情報を使えません');return}
    navigator.geolocation.getCurrentPosition(function(p){
      var lat=Math.round(p.coords.latitude*1000)/1000,lon=Math.round(p.coords.longitude*1000)/1000;
      wget('https://api.bigdatacloud.net/data/reverse-geocode-client?latitude='+lat+'&longitude='+lon+'&localityLanguage=ja')
        .then(function(r){return r.city||r.locality||r.principalSubdivision||'現在地'}).catch(function(){return '現在地'})
        .then(function(n){setWeather({city:n,lat:lat,lon:lon,mode:'gps'});done(null)});
    },function(err){done(err&&err.code===1?'位置情報が許可されていません。Windowsの「設定 > プライバシーとセキュリティ > 位置情報」がオンか確認してください':'現在地を取得できませんでした')},{enableHighAccuracy:true,timeout:12000,maximumAge:600000});
  }
  function loadWeather(){
    var c=$('cWeather');c.hidden=!ui.show.weather;if(!ui.show.weather)return;
    var w=ui.weather;c.textContent='';
    c.appendChild(el('div',{class:'ch'},[el('h3',{text:(w.mode==='gps'?'現在地の天気 · ':'天気 · ')+w.city}),el('button',{class:'btn small ghost',text:w.detail?'簡易表示':'詳しく',onclick:function(){ui.weather.detail=!ui.weather.detail;save();loadWeather()}}),el('button',{class:'btn small ghost',text:'場所を変更',onclick:changeCity})]));
    var body=el('div',{class:'muted',text:'読み込み中…'});c.appendChild(body);
    var key='mintWx2',cached=null;
    try{cached=JSON.parse(localStorage.getItem(key)||'null')}catch(e){}
    if(cached&&cached.lat===w.lat&&cached.lon===w.lon&&Date.now()-cached.t<15*60*1000){showWx(body,cached.d);return}
    wget('https://api.open-meteo.com/v1/forecast?latitude='+encodeURIComponent(w.lat)+'&longitude='+encodeURIComponent(w.lon)+'&current=temperature_2m,apparent_temperature,weather_code,relative_humidity_2m,wind_speed_10m,precipitation&hourly=temperature_2m,precipitation_probability,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,sunrise,sunset,uv_index_max&timezone=auto&forecast_days=4')
    .then(function(d){try{localStorage.setItem(key,JSON.stringify({t:Date.now(),lat:w.lat,lon:w.lon,d:d}))}catch(e){}showWx(body,d)})
    .catch(function(){body.textContent='天気を取得できませんでした(オフラインの可能性があります)'});
  }
  function hm(s){return s?String(s).slice(11,16):'-'}
  function showWx(body,d){
    body.textContent='';body.className='';
    var cu=d.current,dl=d.daily,w=ui.weather;
    body.appendChild(el('div',{class:'wnow'},[icon(cu.weather_code),el('div',{},[el('div',{class:'wt',text:Math.round(cu.temperature_2m)+'°C'}),el('div',{text:label(cu.weather_code)}),el('div',{class:'muted small',text:'湿度 '+cu.relative_humidity_2m+'% · 風 '+Math.round(cu.wind_speed_10m)+' km/h'})])]));
    if(w.detail){
      var info=el('div',{class:'muted small',style:'display:grid;grid-template-columns:1fr 1fr;gap:2px 12px'},[
        el('span',{text:'体感 '+Math.round(cu.apparent_temperature)+'°C'}),el('span',{text:'降水 '+cu.precipitation+' mm'}),
        el('span',{text:'日の出 '+hm(dl.sunrise&&dl.sunrise[0])}),el('span',{text:'日の入り '+hm(dl.sunset&&dl.sunset[0])}),
        el('span',{text:'最大UV '+(dl.uv_index_max&&dl.uv_index_max[0]!=null?Math.round(dl.uv_index_max[0]*10)/10:'-')}),el('span',{text:w.mode==='gps'?'緯度経度 '+w.lat+', '+w.lon:''})]);
      body.appendChild(info);
      var hr=d.hourly||{},now=cu.time?String(cu.time).slice(0,13):'',start=0;
      for(var k=0;k<(hr.time||[]).length;k++){if(String(hr.time[k]).slice(0,13)>=now){start=k;break}}
      var strip=el('div',{style:'display:flex;gap:6px;overflow-x:auto;padding-bottom:4px'});
      for(var n=start;n<start+10&&n<(hr.time||[]).length;n+=1){
        var h=el('div',{class:'wd',style:'min-width:52px;flex:none'},[el('div',{text:String(hr.time[n]).slice(11,13)+'時'}),icon(hr.weather_code[n]),el('div',{text:Math.round(hr.temperature_2m[n])+'°'}),el('div',{class:'muted',text:(hr.precipitation_probability[n]==null?'-':hr.precipitation_probability[n])+'%'})]);
        strip.appendChild(h);
      }
      body.appendChild(strip);
    }
    var days=el('div',{class:'wdays'});
    for(var i=0;i<(dl.time||[]).length&&i<4;i++){
      var dt=new Date(dl.time[i]+'T00:00:00'),nm=i===0?'今日':i===1?'明日':(dt.getMonth()+1)+'/'+dt.getDate();
      days.appendChild(el('div',{class:'wd'},[el('div',{text:nm}),icon(dl.weather_code[i]),el('div',{text:Math.round(dl.temperature_2m_max[i])+'° / '+Math.round(dl.temperature_2m_min[i])+'°'}),el('div',{class:'muted',text:'降水 '+(dl.precipitation_probability_max[i]==null?'-':dl.precipitation_probability_max[i])+'%'})]));
    }
    body.appendChild(days);
  }
  function changeCity(){
    var n=el('input',{type:'text',value:ui.weather.mode==='gps'?'':ui.weather.city,placeholder:'都市名(例: 大阪、札幌、Seattle)'}),err=el('div',{class:'small',style:'color:var(--red)'});
    function go2(){
      var name=n.value.trim();if(!name)return;err.textContent='検索中…';
      geocode(name).then(function(p){if(!p){err.textContent='見つかりませんでした。別の表記(例: 大阪市 / Osaka)も試してください';return}setWeather({city:p.name,lat:p.lat,lon:p.lon,mode:'city'});closeModal()});
    }
    n.addEventListener('keydown',function(e){if(e.key==='Enter')go2()});
    modal('天気の場所',el('div',{style:'display:flex;flex-direction:column;gap:10px'},[n,err,el('button',{class:'btn',text:'現在地を使う(位置情報を許可)',onclick:function(){err.style.color='var(--sub)';err.textContent='現在地を取得中…';useGps(function(m){if(m){err.style.color='var(--red)';err.textContent=m}else closeModal()})}}),el('div',{class:'muted small',text:'現在地の座標はこの端末の中にだけ保存され、天気の取得にだけ使います。'})]),[
      el('button',{class:'btn',text:'キャンセル',onclick:closeModal}),el('button',{class:'btn primary',text:'設定',onclick:go2})]);
    n.focus();n.select();
  }

  /* ---------- ミニタスク ---------- */
  function drawTodo(){
    var c=$('cTodo');c.hidden=!ui.show.todo;if(!ui.show.todo)return;c.textContent='';
    var left=ui.todos.filter(function(t){return!t.d}).length;
    c.appendChild(el('div',{class:'ch'},[el('h3',{text:'ミニタスク'}),el('span',{class:'badge',text:left+' 件'}),ui.todos.some(function(t){return t.d})?el('button',{class:'btn small ghost',text:'完了を削除',onclick:function(){ui.todos=ui.todos.filter(function(t){return!t.d});save();drawTodo()}}):null]));
    var inp=el('input',{type:'text',placeholder:'タスクを追加して Enter',maxlength:'200'});
    inp.addEventListener('keydown',function(e){if(e.key==='Enter'&&inp.value.trim()&&ui.todos.length<100){ui.todos.unshift({t:inp.value.trim(),d:false});save();drawTodo()}});
    c.appendChild(inp);
    var list=el('div',{class:'tlist'});
    if(!ui.todos.length)list.appendChild(el('div',{class:'muted small',text:'タスクはありません'}));
    ui.todos.forEach(function(t,i){
      var cb=el('input',{type:'checkbox'});cb.checked=!!t.d;
      cb.addEventListener('change',function(){t.d=cb.checked;save();drawTodo()});
      list.appendChild(el('div',{class:'todo'+(t.d?' done':'')},[cb,el('span',{class:'tx',text:t.t}),el('button',{title:'削除',text:'✕',onclick:function(){ui.todos.splice(i,1);save();drawTodo()}})]));
    });
    c.appendChild(list);
  }

  /* ---------- メモ ---------- */
  function drawNotes(){
    var c=$('cNotes');c.hidden=!ui.show.notes;if(!ui.show.notes)return;c.textContent='';
    var tabs=el('div',{class:'ntabs'});
    ui.notes.forEach(function(n,i){
      var name=(n.t||'').split('\n')[0].trim()||'メモ '+(i+1);
      tabs.appendChild(el('button',{class:'ntab'+(i===ui.noteIdx?' on':''),text:name,onclick:function(){ui.noteIdx=i;save();drawNotes()}}));
    });
    if(ui.notes.length<8)tabs.appendChild(el('button',{class:'ntab',text:'+',title:'メモを追加',onclick:function(){ui.notes.push({t:''});ui.noteIdx=ui.notes.length-1;save();drawNotes()}}));
    c.appendChild(el('div',{class:'ch'},[el('h3',{text:'メモ'}),ui.notes.length>1?el('button',{class:'btn small ghost',text:'このメモを削除',onclick:function(){ui.notes.splice(ui.noteIdx,1);ui.noteIdx=0;save();drawNotes()}}):null]));
    c.appendChild(tabs);
    var ta=el('textarea',{id:'nbody',placeholder:'ここにメモを書くと自動で保存されます',maxlength:'20000'});ta.value=ui.notes[ui.noteIdx].t||'';
    ta.addEventListener('input',function(){ui.notes[ui.noteIdx].t=ta.value;save()});
    ta.addEventListener('blur',function(){drawTabsOnly()});
    c.appendChild(ta);
    function drawTabsOnly(){var tb=c.querySelector('.ntabs');if(!tb)return;var k=tb.children;for(var i=0;i<ui.notes.length&&i<k.length;i++){if(k[i].textContent==='+')continue;k[i].textContent=(ui.notes[i].t||'').split('\n')[0].trim()||'メモ '+(i+1)}}
  }

  /* ---------- ほか ---------- */
  function drawStats(){
    var s=$('stats');s.hidden=!ui.show.stats;
    s.textContent='メモリ '+(stats.memMb||0)+' MB · タブ '+(stats.tabs||0)+'(スリープ '+(stats.sleeping||0)+') · ブロック '+(stats.blocked||0)+' 件'+(stats.accountName?' · '+stats.accountName:'');
  }
  var bg={name:'',dim:30};
  function applyBg(){
    var on=!!bg.name,d=(bg.dim||0)/100;
    document.body.classList.toggle('has-bg',on);
    document.body.style.backgroundImage=on?'linear-gradient(rgba(0,0,0,'+d+'),rgba(0,0,0,'+d+')),url("'+encodeURIComponent(bg.name)+'")':'';
  }
  mint.on('background',function(d){bg={name:d.name||'',dim:d.dim};applyBg()});
  $('custom').addEventListener('click',function(){
    var names={quick:'クイックアクセス',weather:'天気',todo:'ミニタスク',notes:'メモ',stats:'使用状況'};
    var box=el('div');
    Object.keys(names).forEach(function(k){
      var cb=el('input',{type:'checkbox'});cb.checked=!!ui.show[k];
      cb.addEventListener('change',function(){ui.show[k]=cb.checked;save();render()});
      box.appendChild(el('label',{class:'opt'},[el('span',{class:'switch'},[cb,el('span')]),el('span',{text:names[k]})]));
    });
    var dim=el('input',{type:'range',min:'0',max:'80',step:'5',title:'背景の暗さ'});dim.value=bg.dim;
    dim.addEventListener('input',function(){bg.dim=Number(dim.value);applyBg()});
    dim.addEventListener('change',function(){mint.send('setBackgroundDim',{value:Number(dim.value)})});
    box.appendChild(el('h3',{text:'背景'}));
    box.appendChild(el('div',{class:'bgrow'},[
      el('button',{class:'btn small',text:'PCの画像を選ぶ',onclick:function(){mint.send('chooseBackground')}}),
      el('button',{class:'btn small ghost',text:'背景なしに戻す',onclick:function(){mint.send('clearBackground')}})]));
    box.appendChild(el('div',{class:'bgrow'},[el('span',{class:'muted small',text:'暗さ'}),dim]));
    modal('新しいタブをカスタマイズ',box,[el('button',{class:'btn primary',text:'閉じる',onclick:closeModal})]);
  });
  function render(){drawQuick();loadWeather();drawTodo();drawNotes();drawStats()}
  mint.on('uiData',function(d){ui=d.ui||{};norm();render()});
  mint.on('newTabData',function(d){stats=d;bms=d.bookmarks||[];bg={name:d.background||'',dim:d.dim};applyBg();drawQuick();drawStats()});
  norm();render();
  if(ui.weather&&ui.weather.mode==='gps'&&ui.show.weather)setTimeout(function(){useGps(function(){})},800);
  mint.send('getUi');mint.send('getNewTabData');
  // ほかのタブで書いたメモやタスクを取り込んでから編集する
  document.addEventListener('visibilitychange',function(){if(!document.hidden)mint.send('getUi')});
  setTimeout(function(){q.focus()},50);
})();
