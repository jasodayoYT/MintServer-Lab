using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    /// <summary>
    /// 軽量な自動翻訳。待機時メモリ0。翻訳時だけ画面内のテキストを優先して集め、
    /// POSTで改行区切りのまとめ翻訳(個数が合わなければ1件ずつ)→元のDOMへ書き戻す。
    /// 旧版は区切り文字をGoogleに崩されて分割に失敗し、何も翻訳されなかった。
    /// </summary>
    static class Translator
    {
        static readonly HttpClient Http = MakeHttp();

        static HttpClient MakeHttp()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) MintLite");
            return c;
        }

        public static async Task<string> DetectPageLangAsync(CoreWebView2 web)
        {
            try
            {
                string res = await web.ExecuteScriptAsync(
                    "(function(){var l=(document.documentElement.lang||'').toLowerCase().split(/[-_]/)[0];" +
                    "if(l)return l;" +
                    "var t=(document.body?document.body.innerText:'').slice(0,400);" +
                    "if(/[\\u3040-\\u30ff\\u4e00-\\u9faf]/.test(t))return 'ja';" +
                    "if(/[a-zA-Z]{4,}/.test(t))return 'en';" +
                    "return '';})()");
                return Store.J.Deserialize<string>(res) ?? "";
            }
            catch { return ""; }
        }

        const string CollectJs = @"(function(){
if(window.__mintTranslated){
  var L=window.__mintOrig||[];
  for(var i=0;i<L.length;i++){var it=L[i];try{if(it.k)it.n.setAttribute(it.k,it.o);else it.n.nodeValue=it.o;}catch(e){}}
  window.__mintTranslated=false;window.__mintOrig=null;if(window.__mintTrObs){window.__mintTrObs.disconnect();window.__mintTrObs=null}
  return 'reverted';
}
var skip={SCRIPT:1,STYLE:1,NOSCRIPT:1,CODE:1,PRE:1,TEXTAREA:1,SELECT:1,SVG:1,IFRAME:1};
var vh=window.innerHeight||800,vis=[],rest=[];
var re=/^[\d\s\p{P}\p{S}]+$/u;
var w=document.createTreeWalker(document.body||document.documentElement,NodeFilter.SHOW_TEXT,null,false),n,seen=0;
while((n=w.nextNode())&&seen<6000){
  seen++;
  var p=n.parentNode;
  if(!p||skip[String(p.nodeName).toUpperCase()]||p.isContentEditable)continue;
  var v=n.nodeValue;
  if(!v||v.trim().length<2||re.test(v))continue;
  var it={n:n,k:null,o:v,t:v.length>500?v.slice(0,500):v};
  var r=p.getBoundingClientRect?p.getBoundingClientRect():null;
  if(r&&r.width>0&&r.bottom>-200&&r.top<vh*2.5)vis.push(it);else rest.push(it);
}
var els=document.querySelectorAll('[placeholder],[title],img[alt]');
for(var j=0;j<els.length&&j<150;j++){
  var el=els[j];
  ['placeholder','title','alt'].forEach(function(k){
    var av=el.getAttribute&&el.getAttribute(k);
    if(av&&av.trim().length>=2&&!re.test(av))vis.push({n:el,k:k,o:av,t:av.slice(0,300)});
  });
}
var all=vis.concat(rest).slice(0,2500);
window.__mintOrig=all;
return JSON.stringify(all.map(function(x){return x.t;}));
})()";

        const string ApplyJs = @"(function(arr,off){
var L=window.__mintOrig||[];
for(var i=0;i<arr.length&&off+i<L.length;i++){
  var t=arr[i];if(!t)continue;var it=L[off+i];
  try{
    if(it.k)it.n.setAttribute(it.k,t);
    else if(it.n.nodeValue!==null){
      var a=it.o.match(/^\s*/)[0],b=it.o.match(/\s*$/)[0];
      it.n.nodeValue=a+t+b;
    }
  }catch(e){}
}
window.__mintTranslated=true;
})(";

        /// <summary>戻り値: ""translated"" / ""reverted"" / ""failed"" / ""empty""</summary>
        public static async Task<string> TranslatePageAsync(CoreWebView2 web, string targetLang)
        {
            if (web == null) return "failed";
            try
            {
                string prep = await web.ExecuteScriptAsync(CollectJs);
                string decoded = Store.J.Deserialize<string>(prep);
                if (decoded == "reverted") return "reverted";
                if (string.IsNullOrEmpty(decoded)) return "empty";
                var texts = Store.J.Deserialize<string[]>(decoded);
                if (texts == null || texts.Length == 0) return "empty";

                int okCount = 0;
                // 画面内の文から順に、できた分ずつ画面のDOMへ差し替える
                await TranslateTextsAsync(texts, targetLang, async (off, part) =>
                {
                    int n = part.Count(x => !string.IsNullOrEmpty(x));
                    if (n == 0) return;
                    okCount += n;
                    await web.ExecuteScriptAsync(ApplyJs + Store.J.Serialize(part) + "," + off + ")");
                });
                return okCount == 0 ? "failed" : "translated";
            }
            catch { return "failed"; }
        }

        /// <summary>複数の文をまとめて翻訳する(自己テストからも使う)。失敗した要素は null。</summary>
        public static async Task<string[]> TranslateTextsAsync(string[] texts, string lang, Func<int, string[], Task> onBatch = null)
        {
            var result = new string[texts.Length];
            var batches = new List<int[]>();
            int start = 0;
            while (start < texts.Length)
            {
                int end = start, chars = 0;
                while (end < texts.Length && end - start < 25 && (chars + texts[end].Length < 3000 || end == start)) { chars += texts[end].Length; end++; }
                batches.Add(new[] { start, end });
                start = end;
            }
            var gate = new SemaphoreSlim(3);
            var tasks = batches.Select(async b =>
            {
                await gate.WaitAsync();
                try
                {
                    var part = texts.Skip(b[0]).Take(b[1] - b[0]).ToArray();
                    var r = await TranslateBatchAsync(part, lang);
                    for (int i = 0; i < r.Length; i++) result[b[0] + i] = r[i];
                    if (onBatch != null) await onBatch(b[0], r);
                }
                finally { gate.Release(); }
            }).ToArray();
            await Task.WhenAll(tasks);
            return result;
        }

        static async Task<string[]> TranslateBatchAsync(string[] texts, string lang)
        {
            var clean = texts.Select(t => Regex.Replace(t ?? "", @"\s*[\r\n]+\s*", " ").Trim()).ToArray();
            string joined = string.Join("\n", clean);
            string res = await PostTranslateAsync(joined, lang);
            if (res != null)
            {
                var parts = res.Split('\n');
                if (parts.Length == clean.Length) return parts.Select(p => p.Trim()).ToArray();
            }
            // 個数が合わない/失敗 → 1件ずつ
            var one = new string[clean.Length];
            var gate = new SemaphoreSlim(4);
            await Task.WhenAll(clean.Select(async (t, i) =>
            {
                await gate.WaitAsync();
                try { one[i] = await PostTranslateAsync(t, lang); }
                finally { gate.Release(); }
            }));
            return one;
        }

        static async Task<string> PostTranslateAsync(string text, string lang)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&dt=t&tl=" + Uri.EscapeDataString(lang);
                    var body = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("q", text) });
                    var resp = await Http.PostAsync(url, body);
                    if (!resp.IsSuccessStatusCode) { await Task.Delay(300); continue; }
                    string json = await resp.Content.ReadAsStringAsync();
                    var root = Store.J.DeserializeObject(json) as object[];
                    if (root == null || root.Length == 0) return null;
                    var segs = root[0] as object[];
                    if (segs == null) return null;
                    var sb = new StringBuilder();
                    foreach (var s in segs)
                    {
                        var pair = s as object[];
                        if (pair != null && pair.Length > 0 && pair[0] != null) sb.Append(pair[0].ToString());
                    }
                    return sb.ToString();
                }
                catch { await Task.Delay(300); }
            }
            return null;
        }
    }
}
