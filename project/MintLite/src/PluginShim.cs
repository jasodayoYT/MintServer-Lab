namespace MintLite
{
    /// <summary>API プラグインの隔離ワールドにだけ入れる window.mint。ウェブページ側からは見えない。</summary>
    static class PluginShim
    {
        public const string Source = @"(function(){
if(globalThis.mint)return;
var P={},E={},seq=0,styles=[];
function call(api,args){return new Promise(function(ok,ng){var id=++seq;P[id]=[ok,ng];try{__mintCall(JSON.stringify({id:id,api:api,args:args||[]}))}catch(e){delete P[id];ng(e)}})}
function f(api){return function(){return call(api,Array.prototype.slice.call(arguments))}}
function ev(name){return function(fn){if(typeof fn!=='function')return;var first=!E[name];(E[name]=E[name]||[]).push(fn);if(first)call('subscribe',[name]);return function(){E[name]=(E[name]||[]).filter(function(x){return x!==fn})}}}
function run(name,data){var out;(E[name]||[]).slice().forEach(function(fn){try{var r=fn(data);if(r!==undefined&&out===undefined)out=r}catch(e){call('debug.log',['error',String(e&&e.stack||e)])}});return out}
globalThis.__mintReply=function(id,ok,v){var p=P[id];if(!p)return;delete P[id];if(ok)p[0](v);else{var e=new Error(v.message);e.code=v.code;p[1](e)}};
globalThis.__mintEvent=function(name,data){
 if(name==='runtime.onMessage'){Promise.resolve(run(name,data.message)).then(function(r){call('runtime.respond',[data.id,r===undefined?null:r])},function(){call('runtime.respond',[data.id,null])});return}
 run(name,data)};
globalThis.__mintUnload=function(){run('plugin.onUnload');E={};styles.forEach(function(s){s.remove()});styles=[]};
globalThis.__mintStyle=function(css){var s=document.createElement('style');s.textContent=css;(document.head||document.documentElement).appendChild(s);styles.push(s)};
function ns(o,path){return new Proxy(o,{get:function(t,k){if(k in t||typeof k!=='string'||k==='then')return t[k];return function(){var e=new Error('この API は未実装です: mint.'+(path?path+'.':'')+k);e.code='NOT_IMPLEMENTED';return Promise.reject(e)}}})}
var m={
 settings:ns({registerPage:f('settings.registerPage'),get:f('settings.get'),set:f('settings.set'),reset:f('settings.reset'),onChanged:ev('settings.onChanged'),onButton:ev('settings.onButton')},'settings'),
 storage:{local:ns({get:f('storage.get'),set:f('storage.set'),remove:f('storage.remove'),clear:f('storage.clear'),getBytesInUse:f('storage.getBytesInUse')},'storage.local')},
 tabs:ns({query:f('tabs.query'),getCurrent:f('tabs.getCurrent'),get:f('tabs.get'),create:f('tabs.create'),update:f('tabs.update'),reload:f('tabs.reload'),remove:f('tabs.remove'),activate:f('tabs.activate')},'tabs'),
 events:ns({},'events'),
 runtime:ns({sendMessage:f('runtime.sendMessage'),onMessage:ev('runtime.onMessage'),onStartup:ev('runtime.onStartup'),onSuspend:ev('runtime.onSuspend'),onResume:ev('runtime.onResume')},'runtime'),
 alarms:ns({create:f('alarms.create'),clear:f('alarms.clear'),onAlarm:ev('alarms.onAlarm')},'alarms'),
 notifications:ns({show:f('notifications.show'),update:f('notifications.update'),clear:f('notifications.clear'),onClicked:ev('notifications.onClicked')},'notifications'),
 permissions:ns({contains:f('permissions.contains')},'permissions'),
 debug:ns({log:function(x){return call('debug.log',['info',String(x)])},warn:function(x){return call('debug.log',['warn',String(x)])},error:function(x){return call('debug.log',['error',String(x)])},getLogs:f('debug.getLogs'),clearLogs:f('debug.clearLogs')},'debug'),
 plugin:ns({getManifest:f('plugin.getManifest'),getVersion:f('plugin.getVersion'),onUnload:ev('plugin.onUnload'),onLoad:function(fn){setTimeout(fn,0)}},'plugin'),
 // 未実装 namespace も Proxy として公開し、呼び出し時に code=NOT_IMPLEMENTED を返す。
 ui:ns({},'ui'), media:ns({},'media'), contextMenus:ns({},'contextMenus'), commands:ns({},'commands'),
 network:ns({},'network'), downloads:ns({},'downloads'), bookmarks:ns({},'bookmarks'), history:ns({},'history')
};
['onTabCreated','onTabUpdated','onTabRemoved','onNavigation','onPageReady','onUrlChanged','onVisibilityChanged','onWindowStateChanged','onBeforeClose'].forEach(function(n){m.events[n]=ev('events.'+n)});
globalThis.mint=ns(m,'');
})();";
    }
}
