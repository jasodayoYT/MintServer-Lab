using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace MintLite
{
    partial class MainForm
    {
        List<CatalogEntry> catalog = new List<CatalogEntry>();
        bool catalogBusy;

        /// <summary>設定画面からの配布一覧の操作。処理したら true。</summary>
        bool HandleCatalogMessage(Tab t, string cmd, Dictionary<string, object> msg)
        {
            string id = msg.ContainsKey("id") ? Convert.ToString(msg["id"]) : "";
            switch (cmd)
            {
                case "openPluginPage": OpenPluginPage(Plugins.List.FirstOrDefault(x => x.Manifest.id == id)); return true;
                case "getCatalog": Fire(CatalogAsync(t, null)); return true;
                case "installPlugin": Fire(CatalogAsync(t, id)); return true;
            }
            return false;
        }

        async Task CatalogAsync(Tab t, string installId)
        {
            var web = t.Web;
            if (web == null || catalogBusy) return;
            catalogBusy = true;
            string error = "";
            try
            {
                if (installId == null) catalog = await PluginCatalog.FetchAsync();
                else
                {
                    var e = catalog.FirstOrDefault(x => x.id == installId);
                    if (e != null)
                    {
                        await PluginCatalog.InstallAsync(e);
                        Plugins.Load();
                        PluginsChanged();
                        if (!t.Closed && t.Web == web) { SendSettingsToWeb(web); ToastTo(web, "追加しました。「インストール済み」のスイッチで有効にできます"); }
                    }
                }
            }
            catch (Exception ex) { Log.Error("catalog", ex); error = installId == null ? "配布一覧を取得できませんでした" : "追加できませんでした"; }
            finally { catalogBusy = false; }
            if (t.Closed || t.Web != web) return;
            Post(web, new
            {
                cmd = "catalogData",
                error,
                items = catalog.Select(e =>
                {
                    var have = Plugins.List.FirstOrDefault(p => p.Manifest.id == e.id);
                    return new { e.id, e.name, e.version, e.description, installed = have == null ? "" : have.Manifest.version };
                }).ToList()
            });
        }
    }
}
