using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    /// <summary>サイトごとの設定(アドレスバー左の印を押すと開く)</summary>
    partial class MainForm
    {
        bool BlockOffFor(string host) { return !string.IsNullOrEmpty(host) && S.BlockOffHosts.Contains(host); }

        bool BlockOn(Tab t) { return S.Block && !BlockOffFor(t.HostName); }

        string CosmeticSource()
        {
            var off = new List<string> { "mint.example" };
            off.AddRange(S.BlockOffHosts);
            return "if(" + Store.J.Serialize(off) + ".indexOf(location.hostname)<0){" + Blocker.CosmeticScript + "}";
        }

        void ApplySiteMute(Tab t)
        {
            if (t.Web == null) return;
            bool want = !string.IsNullOrEmpty(t.HostName) && S.MutedHosts.Contains(t.HostName);
            try
            {
                if (want) { t.Web.IsMuted = true; t.SiteMuted = true; }
                else if (t.SiteMuted) { t.Web.IsMuted = false; t.SiteMuted = false; } // 手でミュートしたタブはそのまま
            }
            catch (Exception ex) { Log.Error("site-mute", ex); }
        }

        void ShowSiteMenu(Control at)
        {
            var t = cur;
            if (t == null) return;
            string host = Blocker.ExtractHost(t.Url);
            var m = MenuStyle.New(theme);
            if (!t.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || host == "mint.example" || string.IsNullOrEmpty(host))
            {
                m.Items.Add(new ToolStripMenuItem("このページには設定がありません") { Enabled = false });
                m.Show(at, new Point(0, at.Height + 6));
                return;
            }
            m.Items.Add(new ToolStripMenuItem(host) { Enabled = false });

            var kinds = new[]
            {
                new KeyValuePair<CoreWebView2PermissionKind, string>(CoreWebView2PermissionKind.Notifications, "通知"),
                new KeyValuePair<CoreWebView2PermissionKind, string>(CoreWebView2PermissionKind.Camera, "カメラ"),
                new KeyValuePair<CoreWebView2PermissionKind, string>(CoreWebView2PermissionKind.Microphone, "マイク"),
                new KeyValuePair<CoreWebView2PermissionKind, string>(CoreWebView2PermissionKind.Geolocation, "位置情報"),
            };
            foreach (var pair in kinds)
            {
                string kind = pair.Key.ToString();
                var saved = PERMS.FirstOrDefault(p => p.Origin == host && p.Kind == kind);
                var sub = new ToolStripMenuItem(pair.Value + ": " + (saved == null ? "初期設定" : saved.Allow ? "許可" : "ブロック"));
                foreach (var choice in new bool?[] { null, true, false })
                {
                    bool? value = choice;
                    var item = new ToolStripMenuItem(value == null ? "初期設定に戻す" : value.Value ? "許可" : "ブロック")
                    { Checked = value == null ? saved == null : saved != null && saved.Allow == value.Value };
                    item.Click += (s, e) => SetSitePermission(t, host, pair.Key, value);
                    sub.DropDownItems.Add(item);
                }
                m.Items.Add(sub);
            }
            m.Items.Add(new ToolStripSeparator());
            Item(m, "このサイトで広告ブロック", "", (s, e) =>
            {
                if (!S.BlockOffHosts.Remove(host)) S.BlockOffHosts.Add(host);
                SaveSiteSettings();
                RefreshCosmetic();
                if (t.Web != null) t.Web.Reload();
            }, !BlockOffFor(host)).Enabled = S.Block;
            Item(m, "このサイトの音を消す", "", (s, e) =>
            {
                if (!S.MutedHosts.Remove(host)) S.MutedHosts.Add(host);
                SaveSiteSettings();
                foreach (var x in tabs) ApplySiteMute(x);
                if (sideTab != null) ApplySiteMute(sideTab);
                RefreshBar();
            }, S.MutedHosts.Contains(host));
            m.Show(at, new Point(0, at.Height + 6));
        }

        void SaveSiteSettings() { if (!inPrivate) Store.Save("settings.json", S); }

        void SetSitePermission(Tab t, string host, CoreWebView2PermissionKind kind, bool? allow)
        {
            string name = kind.ToString();
            PERMS.RemoveAll(p => p.Origin == host && p.Kind == name);
            if (allow != null) PERMS.Add(new SitePermission { Origin = host, Kind = name, Allow = allow.Value });
            SavePerms();
            // WebView2 側が覚えている答えも合わせる
            try
            {
                Uri u;
                if (t.Web != null && Uri.TryCreate(t.Url, UriKind.Absolute, out u))
                    Fire(t.Web.Profile.SetPermissionStateAsync(kind, u.GetLeftPart(UriPartial.Authority),
                        allow == null ? CoreWebView2PermissionState.Default : allow.Value ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny));
            }
            catch (Exception ex) { Log.Error("site-permission", ex); }
            ShowToast("次に読み込んだ時から反映します", 2000);
        }

        /// <summary>広告の枠を隠すスクリプトを、例外サイトの一覧を反映して登録し直す</summary>
        void RefreshCosmetic()
        {
            var all = tabs.ToList();
            if (sideTab != null) all.Add(sideTab);
            foreach (var t in all)
            {
                if (t.Web != null && !string.IsNullOrEmpty(t.CosmeticId)) { t.Web.RemoveScriptToExecuteOnDocumentCreated(t.CosmeticId); t.CosmeticId = null; }
                Fire(ApplyBlockAsync(t));
            }
        }
    }
}
