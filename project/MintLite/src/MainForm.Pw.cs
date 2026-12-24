using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    /// <summary>パスワードの保存・自動入力(Chromeの機能を参考)。保存先はこのPC内で、Windows(DPAPI)で暗号化。</summary>
    static class PwScript
    {
        public const string Script = @"(function(){
try{
if(window.__mintPw||location.hostname==='mint.example')return;window.__mintPw=1;
var W=window.chrome&&window.chrome.webview;if(!W)return;
if(location.protocol!=='https:'&&location.hostname!=='localhost')return;
function post(o){try{W.postMessage(o)}catch(e){}}
function vis(e){return e&&(e.offsetParent!==null||e===document.activeElement)}
function userOf(pw){
  var scope=pw.form||document,c=scope.querySelectorAll('input[type=text],input[type=email],input[type=tel],input:not([type])'),best=null;
  for(var i=0;i<c.length;i++){var x=c[i];if((x.compareDocumentPosition(pw)&Node.DOCUMENT_POSITION_FOLLOWING)&&vis(x))best=x;}
  return best;
}
function isUser(t){if(!t||t.tagName!=='INPUT')return false;var ty=(t.type||'text').toLowerCase();if(ty!=='text'&&ty!=='email'&&ty!=='tel')return false;var a=((t.autocomplete||'')+' '+(t.name||'')+' '+(t.id||'')+' '+(t.type||'')).toLowerCase();return /user|mail|login|account|id|tel|name/.test(a)||!!(t.form&&t.form.querySelector('input[type=password]'))}
function capture(root){
  var pws=Array.prototype.filter.call((root||document).querySelectorAll('input[type=password]'),function(p){return p.value});
  if(!pws.length)return;
  var pw=pws.length>=3?pws[1]:pws[0],u=userOf(pw);
  post({mintCred:{u:u?u.value:'',p:pw.value}});
}
document.addEventListener('submit',function(e){var f=e.target;if(f&&f.querySelector&&f.querySelector('input[type=password]'))capture(f)},true);
document.addEventListener('keydown',function(e){if(e.key==='Enter'&&e.target&&e.target.type==='password')capture(e.target.form||document)},true);
document.addEventListener('click',function(e){var b=e.target.closest&&e.target.closest('button,input[type=submit],[role=button]');if(!b)return;var s=b.form||document;if(s.querySelector&&s.querySelector('input[type=password]'))capture(s)},true);
var last=0,target=null;
function setVal(el,v){var d=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value');d.set.call(el,v);el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}))}
function fields(){var pw=null,ps=document.querySelectorAll('input[type=password]');for(var i=0;i<ps.length;i++)if(vis(ps[i])){pw=ps[i];break}
  var u=pw?userOf(pw):(isUser(target)?target:null);return{pw:pw,u:u}}
function chooser(users,at){
  var old=document.getElementById('__mintPick');if(old)old.remove();
  var d=document.createElement('div');d.id='__mintPick';
  var r=at.getBoundingClientRect();
  d.style.cssText='position:fixed;z-index:2147483647;left:'+r.left+'px;top:'+(r.bottom+2)+'px;min-width:'+Math.max(180,r.width)+'px;background:#fff;color:#202124;border:1px solid #dadce0;border-radius:12px;box-shadow:0 2px 8px rgba(0,0,0,.25);padding:4px;font:13px sans-serif';
  users.forEach(function(n){var b=document.createElement('div');b.textContent=n;b.style.cssText='padding:7px 12px;cursor:pointer;border-radius:8px';
    b.onmouseenter=function(){b.style.background='#f1f3f4'};b.onmouseleave=function(){b.style.background=''};
    b.onmousedown=function(ev){ev.preventDefault();d.remove();post({mintCredPick:{u:n}})};d.appendChild(b)});
  document.body.appendChild(d);setTimeout(function(){document.addEventListener('mousedown',function h(){var x=document.getElementById('__mintPick');if(x)x.remove();document.removeEventListener('mousedown',h,true)},true)},0);
}
function fill(d){
  var f=fields();
  if(d.users&&d.users.length>1&&!d.picked){chooser(d.users,f.u||f.pw||target||document.body);return}
  if(f.u&&d.u)setVal(f.u,d.u);
  if(f.pw&&d.p)setVal(f.pw,d.p);
}
document.addEventListener('focusin',function(e){
  if(!e.isTrusted)return;var t=e.target;if(!t||t.tagName!=='INPUT')return;
  if(t.type==='password'||isUser(t)){target=t;var n=Date.now();if(n-last<1500)return;last=n;post({mintCredReq:1})}
},true);
W.addEventListener('message',function(ev){var d=ev.data;if(d&&d.mintFill)fill(d.mintFill)});
}catch(e){}
})();";
    }

    class PasswordPrompt : Form
    {
        public enum Result { Save, NotNow, Never }
        public Result Choice = Result.NotNow;

        public PasswordPrompt(ThemePalette th, string site, string user, bool update)
        {
            Text = update ? "パスワードを更新しますか？" : "パスワードを保存しますか？";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(420, 190);
            BackColor = th.MenuBg; ForeColor = th.TextActive; Font = AppFonts.UI(9.5f);
            var h = new Label { Text = Text, Font = AppFonts.UI(12f, FontStyle.Bold), AutoSize = false, Bounds = new Rectangle(20, 16, 380, 28) };
            var l1 = new Label { Text = "サイト: " + site, AutoSize = false, Bounds = new Rectangle(20, 54, 380, 22), AutoEllipsis = true };
            var l2 = new Label { Text = "ユーザー名: " + (string.IsNullOrEmpty(user) ? "(なし)" : user), AutoSize = false, Bounds = new Rectangle(20, 78, 380, 22), AutoEllipsis = true };
            var l3 = new Label { Text = "パスワード: ••••••••(この端末で暗号化して保存します)", AutoSize = false, Bounds = new Rectangle(20, 102, 380, 22), ForeColor = th.TextSub };
            Controls.AddRange(new Control[] { h, l1, l2, l3 });
            Button Mk(string t, int x, int w, Result r, bool primary)
            {
                var b = new Button { Text = t, Bounds = new Rectangle(x, 142, w, 32), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = AppFonts.UI(9.5f) };
                b.FlatAppearance.BorderColor = th.Border; b.FlatAppearance.BorderSize = primary ? 0 : 1;
                b.BackColor = primary ? th.Accent : th.MenuBg; b.ForeColor = primary ? (th.IsDark ? Color.FromArgb(32, 33, 36) : Color.White) : th.Accent;
                b.Click += (s, e) => { Choice = r; DialogResult = DialogResult.OK; Close(); };
                return b;
            }
            var save = Mk(update ? "更新" : "保存", 20, 80, Result.Save, true);
            Controls.Add(save); Controls.Add(Mk("今回はしない", 108, 110, Result.NotNow, false)); Controls.Add(Mk("このサイトでは保存しない", 226, 174, Result.Never, false));
            AcceptButton = save;
        }
    }

    partial class MainForm
    {
        static string SiteOf(string url)
        {
            string h = Blocker.ExtractHost(url ?? "");
            return h.StartsWith("www.") ? h.Substring(4) : h;
        }

        static bool SiteMatch(string saved, string host)
        {
            if (string.IsNullOrEmpty(saved) || string.IsNullOrEmpty(host)) return false;
            saved = saved.ToLowerInvariant(); host = host.ToLowerInvariant();
            return saved == host || host.EndsWith("." + saved);
        }

        bool NeverSaveHas(string site)
        {
            return (S.NeverSaveSites ?? "").Split(new[] { ',', ';', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries).Any(x => x.Trim().ToLowerInvariant() == site);
        }

        DateTime verifiedAt = DateTime.MinValue;
        bool verifying;
        Timer clipTimer;
        string clipText;
        string lastCredKey = ""; DateTime lastCredAt = DateTime.MinValue; bool pwPromptOpen;

        void OnCredCaptured(Tab t, string source, object o)
        {
            if (inPrivate || !S.SavePasswords || pwPromptOpen) return;
            var d = o as Dictionary<string, object>; if (d == null) return;
            string user = Convert.ToString(d.ContainsKey("u") ? d["u"] : "") ?? "", pass = Convert.ToString(d.ContainsKey("p") ? d["p"] : "") ?? "";
            string site = SiteOf(source);
            if (site.Length == 0 || pass.Length == 0 || pass.Length > 256 || user.Length > 256 || site == "mint.example") return;
            if (NeverSaveHas(site)) return;
            string key = site + "|" + user + "|" + pass.GetHashCode();
            if (key == lastCredKey && (DateTime.Now - lastCredAt).TotalSeconds < 30) return;
            lastCredKey = key; lastCredAt = DateTime.Now;
            var ex = VAULT.FirstOrDefault(v => v.Site == site && string.Equals(v.Username ?? "", user, StringComparison.OrdinalIgnoreCase));
            bool update = ex != null;
            if (ex != null && AccountManager.Unprotect(ex.EncryptedPassword) == pass) return;
            pwPromptOpen = true;
            BeginInvoke((Action)(() =>
            {
                try
                {
                    using (var dlg = new PasswordPrompt(theme, site, user, update))
                    {
                        dlg.ShowDialog(this);
                        if (dlg.Choice == PasswordPrompt.Result.Save)
                        {
                            if (ex != null) { ex.EncryptedPassword = AccountManager.Protect(pass); ex.Updated = DateTime.Now.ToString("yyyy-MM-dd HH:mm"); }
                            else VAULT.Insert(0, new VaultEntry { Site = site, Username = user, EncryptedPassword = AccountManager.Protect(pass), Updated = DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
                            Store.Save("vault.json", VAULT);
                        }
                        else if (dlg.Choice == PasswordPrompt.Result.Never)
                        {
                            S.NeverSaveSites = (string.IsNullOrWhiteSpace(S.NeverSaveSites) ? "" : S.NeverSaveSites + ",") + site;
                            Store.Save("settings.json", S);
                        }
                    }
                }
                finally { pwPromptOpen = false; }
            }));
        }

        void OnCredRequest(Tab t, string source, string pickUser)
        {
            if (inPrivate || !S.AutoFillPasswords || t.Web == null) return;
            Uri page;
            if (!Uri.TryCreate(source, UriKind.Absolute, out page) || (page.Scheme != Uri.UriSchemeHttps && !page.IsLoopback)) return;
            string host = SiteOf(source);
            if (host.Length == 0 || host == "mint.example") return;
            var list = VAULT.Where(v => SiteMatch(v.Site, host)).ToList();
            if (list.Count == 0) return;
            VaultEntry pick = pickUser != null ? list.FirstOrDefault(v => v.Username == pickUser) : list[0];
            if (pick == null) return;
            string pw = AccountManager.Unprotect(pick.EncryptedPassword);
            try
            {
                t.Web.PostWebMessageAsJson(Store.J.Serialize(new { mintFill = new { u = pick.Username, p = pw, users = list.Select(v => v.Username).Distinct().Take(8).ToList(), picked = pickUser != null } }));
            }
            catch { }
        }

        /// <summary>画面の一覧と保管庫の並びがずれていないか(別のタブで保存すると番号が変わる)</summary>
        bool VaultMatches(int idx, Dictionary<string, object> msg)
        {
            return idx >= 0 && idx < VAULT.Count && msg.ContainsKey("site") && msg.ContainsKey("username")
                && (Convert.ToString(msg["site"]) ?? "") == (VAULT[idx].Site ?? "") && (Convert.ToString(msg["username"]) ?? "") == (VAULT[idx].Username ?? "");
        }

        /// <summary>保管庫の一覧(パスワード本体は含めない)</summary>
        object VaultListForWeb()
        {
            return VAULT.Select((v, i) => new { index = i, site = v.Site, username = v.Username, updated = v.Updated ?? "" }).ToList();
        }

        async Task RevealPasswordAsync(CoreWebView2 web, int idx, string mode)
        {
            if (idx < 0 || idx >= VAULT.Count) return;
            var v = VAULT[idx];
            // 本人確認(Windows Hello など)。成功から60秒は聞き直さない。
            if ((DateTime.UtcNow - verifiedAt).TotalSeconds >= 60)
            {
                if (verifying) return;
                verifying = true;
                try
                {
                    if (!await WinAuth.VerifyAsync(Handle, v.Site + " のパスワードを" + (mode == "copy" ? "コピー" : "表示") + "するため、本人確認をしてください")) return;
                    verifiedAt = DateTime.UtcNow;
                }
                finally { verifying = false; }
                // 確認中にページを移動したり、一覧が変わった場合は何もしない
                if (closing || idx >= VAULT.Count || VAULT[idx] != v || !(web.Source ?? "").StartsWith("https://mint.example/", StringComparison.OrdinalIgnoreCase)) return;
            }
            string pw = AccountManager.Unprotect(v.EncryptedPassword);
            if (mode == "copy")
            {
                try { Clipboard.SetText(pw); } catch { }
                if (clipTimer == null)
                {
                    clipTimer = new Timer { Interval = 60000 };
                    clipTimer.Tick += (s, e) => { clipTimer.Stop(); try { if (Clipboard.ContainsText() && Clipboard.GetText() == clipText) Clipboard.Clear(); } catch { } clipText = null; };
                }
                clipText = pw;
                clipTimer.Stop(); clipTimer.Start();
                ToastTo(web, "コピーしました(60秒後にクリップボードを消去します)");
            }
            else web.PostWebMessageAsJson(Store.J.Serialize(new { cmd = "passwordRevealed", index = idx, password = pw }));
        }
    }
}
