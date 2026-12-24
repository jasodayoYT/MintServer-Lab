using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MintLite
{
    /// <summary>
    /// 高速・低CPUな広告・トラッカーブロッカー。
    /// Uri生成を行わず文字列スライスのみで判定し、ドメイン/例外/URLパターン/コスメティックCSSに対応する。
    /// </summary>
    static class Blocker
    {
        static HashSet<string> blockDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static HashSet<string> allowDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string[] urlPatterns = Array.Empty<string>();
        static string[] allowPatterns = Array.Empty<string>();
        // ホストごとの判定結果(リストを読み直すと消す)。1=例外(許可) 2=ブロック対象ドメイン
        static readonly Dictionary<string, byte> hostCache = new Dictionary<string, byte>(StringComparer.Ordinal);
        const int HostCacheMax = 2000;

        const string BuiltinDomains = @"
doubleclick.net googlesyndication.com googleadservices.com google-analytics.com googletagmanager.com googletagservices.com adservice.google.com
2mdn.net adsense.google.com pagead2.googlesyndication.com fundingchoicesmessages.google.com
amazon-adsystem.com adnxs.com adsrvr.org criteo.com criteo.net taboola.com outbrain.com
scorecardresearch.com quantserve.com hotjar.com hotjar.io mixpanel.com cdn.segment.com amplitude.com
moatads.com rubiconproject.com pubmatic.com openx.net casalemedia.com adform.net smartadserver.com
teads.tv advertising.com bat.bing.com clarity.ms ads.yahoo.com ads-twitter.com analytics.twitter.com
ads.linkedin.com px.ads.linkedin.com analytics.tiktok.com ads.tiktok.com connect.facebook.net
sharethrough.com indexww.com media.net yieldmo.com triplelift.com 33across.com lijit.com sovrn.com
bidswitch.net contextweb.com gumgum.com adroll.com mathtag.com bluekai.com demdex.net krxd.net
everesttech.net rlcdn.com tapad.com agkn.com serving-sys.com flashtalking.com adition.com
fullstory.com mouseflow.com crazyegg.com luckyorange.com newrelic.com nr-data.net sentry.io bugsnag.com
i-mobile.co.jp microad.jp microad.net fout.jp adingo.jp impact-ad.jp popin.cc logly.co.jp nend.net
gssprt.jp ad-stir.com adstir.com geniee.co.jp gmossp-sp.jp yads.c.yimg.jp yjtag.yahoo.co.jp
ads.yimg.jp b97.yahoo.co.jp tg.socdm.com socdm.com ladsp.com fluct.jp adsp.fluct.jp
ssp.adsite.jp zucks.net ad.ad-m.asia dable.io ad.smartnews-ads.com ad-m.asia
cf.i-mobile.co.jp rtb.gsspcln.jp gsspcln.jp bidtheatre.com innovid.com
popads.net popcash.net propellerads.com adsterra.com exoclick.com juicyads.com trafficjunky.net
mgid.com revcontent.com adblade.com adskeeper.co.uk zergnet.com nativo.com
chartbeat.com parsely.com kissmetrics.com heap.io pendo.io intercom.io onesignal.com
branch.io appsflyer.com adjust.com kochava.com singular.net
rakuten-marketing.com linkshare.com accesstrade.net a8.net valuecommerce.com afb.jp felmat.net
";

        static readonly string[] BuiltinPatterns = new[]
        {
            "/pagead/", "/aclk?", "/pcs/activeview", "/ptracking?", "/api/stats/ads",
            "/youtubei/v1/player/ad_break", "/adserver/", "/adservice/", "/ads/ad-",
            "/ad_banner", "/adbanner", "/popunder", "fbevents.js", "/gtag/js",
            "googlesyndication.com", "doubleclick.net", "/prebid", "hb.improvedigital"
        };

        public static int Count { get { return blockDomains.Count + urlPatterns.Length; } }

        public static void Load()
        {
            var bd = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ad = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var up = new List<string>(BuiltinPatterns);
            var ap = new List<string>();

            foreach (var w in BuiltinDomains.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                if (w.Contains(".")) bd.Add(w.Trim().ToLowerInvariant());

            try
            {
                string p = Path.Combine(Store.Dir, "blocklist.txt");
                if (File.Exists(p))
                {
                    foreach (var raw in File.ReadAllLines(p, Encoding.UTF8))
                    {
                        string l = raw.Trim();
                        if (l.Length == 0 || l[0] == '!' || l[0] == '#') continue;
                        int h = l.IndexOf('#');
                        if (h > 0) l = l.Substring(0, h).Trim();
                        if (l.Length == 0) continue;

                        bool isAllow = false;
                        if (l.StartsWith("@@"))
                        {
                            isAllow = true;
                            l = l.Substring(2);
                        }

                        if (l.StartsWith("||"))
                        {
                            string rest = l.Substring(2);
                            int caret = rest.IndexOf('^');
                            if (caret > 0 && caret == rest.Length - 1)
                            {
                                string dom = rest.Substring(0, caret).ToLowerInvariant();
                                if (dom.Contains(".")) { if (isAllow) ad.Add(dom); else bd.Add(dom); }
                                continue;
                            }
                            if (caret > 0) rest = rest.Substring(0, caret) + rest.Substring(caret + 1);
                            if (isAllow) ap.Add(rest.ToLowerInvariant()); else up.Add(rest.ToLowerInvariant());
                            continue;
                        }

                        if (l.StartsWith("/") || l.Contains("*"))
                        {
                            string pat = l.Replace("*", "").ToLowerInvariant();
                            if (pat.Length >= 4) { if (isAllow) ap.Add(pat); else up.Add(pat); }
                            continue;
                        }

                        var parts = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        string d = parts.Length >= 2 && (parts[0] == "0.0.0.0" || parts[0] == "127.0.0.1") ? parts[1] : parts[0];
                        d = d.ToLowerInvariant();
                        if (d.Contains(".") && d != "localhost")
                        {
                            if (isAllow) ad.Add(d); else bd.Add(d);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Error("blocklist", ex); }

            blockDomains = bd;
            allowDomains = ad;
            urlPatterns = up.ToArray();
            allowPatterns = ap.ToArray();
            hostCache.Clear();
        }

        public static void EnsureUserFile()
        {
            try
            {
                Directory.CreateDirectory(Store.Dir);
                string p = Path.Combine(Store.Dir, "blocklist.txt");
                if (!File.Exists(p))
                    File.WriteAllText(p,
                        "# Tsubame ブロックリスト (ABP簡易構文・hosts形式対応)\r\n" +
                        "# 例: example-ads.com / 0.0.0.0 example-ads.com / ||ads.example.com^ / /ad-banner/\r\n" +
                        "# 例外(許可): @@||safe-site.com^\r\n", Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>高速ホスト抽出(Uriオブジェクトを作らない)</summary>
        public static string ExtractHost(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            int schemeEnd = url.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0) return "";

            int start = schemeEnd + 3;
            int authorityEnd = url.Length;
            for (int i = start; i < url.Length; i++)
            {
                char c = url[i];
                if (c == '/' || c == '?' || c == '#') { authorityEnd = i; break; }
            }
            if (authorityEnd <= start) return "";

            // user:password@host の認証情報はホスト名に含めない。
            int at = url.LastIndexOf('@', authorityEnd - 1, authorityEnd - start);
            if (at >= start) start = at + 1;
            if (start >= authorityEnd) return "";

            // IPv6 リテラルは角括弧内にコロンを含むため、閉じ括弧までをホストとして扱う。
            if (url[start] == '[')
            {
                int close = url.IndexOf(']', start);
                if (close < 0 || close >= authorityEnd || close == start + 1) return "";
                return url.Substring(start, close - start + 1).ToLowerInvariant();
            }

            int hostEnd = authorityEnd;
            for (int i = start; i < authorityEnd; i++)
            {
                if (url[i] == ':') { hostEnd = i; break; } // ポート番号を除外
            }
            return hostEnd > start ? url.Substring(start, hostEnd - start).ToLowerInvariant() : "";
        }

        static bool MatchDomainSet(HashSet<string> set, string host)
        {
            string h = host;
            while (true)
            {
                if (set.Contains(h)) return true;
                int i = h.IndexOf('.');
                if (i < 0 || h.IndexOf('.', i + 1) < 0) return false;
                h = h.Substring(i + 1);
            }
        }

        /// <summary>url が止める対象か。ページ自身と同じドメイン、または例外リストなら止めない。</summary>
        static readonly string[] SafeSuffixes = {
            // ログイン(認証)系: ブロックや書き換えをすると開けなくなる
            "accounts.google.com", "accounts.youtube.com", "login.microsoftonline.com", "login.live.com", "appleid.apple.com", "idmsa.apple.com",
            "github.com", "login.yahoo.com", "id.yahoo.co.jp", "auth0.com", "okta.com", "recaptcha.net",
            // 動画の配信(リクエストが多くCPUを食うため判定を省く)
            "googlevideo.com", "ytimg.com", "ggpht.com", "gstatic.com", "googleusercontent.com",
            "nflxvideo.net", "akamaihd.net", "cloudfront.net", "media-amazon.com", "primevideo.com", "aiv-cdn.net", "dmm.com", "nicovideo.jp", "twimg.com" };

        /// <summary>認証系・動画配信系のホストか(判定を省いて軽くし、ログインを壊さない)</summary>
        public static bool IsSafeHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            for (int i = 0; i < SafeSuffixes.Length; i++)
            {
                string sfx = SafeSuffixes[i];
                if (host == sfx || (host.Length > sfx.Length && host.EndsWith("." + sfx, StringComparison.Ordinal))) return true;
            }
            return false;
        }

        public static bool IsAuthUrl(string url)
        {
            string h = ExtractHost(url);
            return h == "accounts.google.com" || h == "accounts.youtube.com" || h.EndsWith(".microsoftonline.com") || h == "login.live.com" || h.EndsWith(".apple.com") && h.StartsWith("appleid") || url.IndexOf("/oauth", StringComparison.OrdinalIgnoreCase) >= 0 || url.IndexOf("/signin", StringComparison.OrdinalIgnoreCase) >= 0 || url.IndexOf("/login", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Spotify Web Player の通信は複数のSpotify管理ドメイン/CDNへ分散する。
        // Spotifyページ上だけで許可し、一般サイトでは通常のブロック規則を維持する。
        static readonly string[] SpotifyServiceSuffixes =
        {
            "spotify.com", "scdn.co", "spotifycdn.com", "spotifycdn.net"
        };

        // Akamai 配信はSpotify専用ホストのみ許可する。akamaized.net全体は許可しない。
        static readonly string[] SpotifyMediaHosts =
        {
            "audio-ak-spotify-com.akamaized.net",
            "audio4-ak-spotify-com.akamaized.net",
            "heads-ak-spotify-com.akamaized.net",
            "heads4-ak-spotify-com.akamaized.net",
            "video-akpcw-cdn-spotify-com.akamaized.net"
        };

        static bool HostEqualsOrIsSubdomain(string host, string suffix)
        {
            return host.Equals(suffix, StringComparison.OrdinalIgnoreCase) ||
                (host.Length > suffix.Length && host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase));
        }

        static bool IsSpotifyWebPlayerPage(string pageHost)
        {
            return string.Equals(pageHost, "open.spotify.com", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pageHost, "accounts.spotify.com", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsSpotifyWebPlayerRequest(string host, string pageHost)
        {
            if (!IsSpotifyWebPlayerPage(pageHost)) return false;
            for (int i = 0; i < SpotifyServiceSuffixes.Length; i++)
                if (HostEqualsOrIsSubdomain(host, SpotifyServiceSuffixes[i])) return true;
            for (int i = 0; i < SpotifyMediaHosts.Length; i++)
                if (string.Equals(host, SpotifyMediaHosts[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsBlocked(string url, string pageHost)
        {
            if (string.IsNullOrEmpty(url)) return false;
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;

            string host = ExtractHost(url);
            if (host.Length == 0 || host == "mint.example") return false;
            if (IsSafeHost(host)) return false;

            byte verdict;
            if (!hostCache.TryGetValue(host, out verdict))
            {
                if (allowDomains.Count > 0 && MatchDomainSet(allowDomains, host)) verdict |= 1;
                if (MatchDomainSet(blockDomains, host)) verdict |= 2;
                if (hostCache.Count >= HostCacheMax) hostCache.Clear();
                hostCache[host] = verdict;
            }
            if ((verdict & 1) != 0) return false;
            for (int i = 0; i < allowPatterns.Length; i++)
                if (url.IndexOf(allowPatterns[i], StringComparison.OrdinalIgnoreCase) >= 0) return false;

            // Spotify Web Playerの認証/API/CDNはブロックリスト対象でも再生に必要。
            // ページがSpotifyのときだけ、Spotify所有ドメインとSpotify専用CDNを許可する。
            if (IsSpotifyWebPlayerRequest(host, pageHost)) return false;

            bool sameOrigin = !string.IsNullOrEmpty(pageHost) &&
                (host == pageHost || host.EndsWith("." + pageHost, StringComparison.Ordinal));

            if (!sameOrigin && (verdict & 2) != 0) return true;

            for (int i = 0; i < urlPatterns.Length; i++)
            {
                if (url.IndexOf(urlPatterns[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (sameOrigin && !urlPatterns[i].StartsWith("/")) continue;
                    return true;
                }
            }
            return false;
        }

        /// <summary>ページ上の広告枠・プロモーション要素を非表示にする軽量コスメティックCSS</summary>
        public const string CosmeticScript = @"(function(){
if(window.__mintCosmetic)return;window.__mintCosmetic=1;
var s=document.createElement('style');
s.id='mint-cosmetic-css';
s.textContent='ins.adsbygoogle,[id^=""google_ads_""],[id^=""div-gpt-ad""],[data-ad-slot],[data-google-query-id],.adsbygoogle,.ad-banner,.ad-container,.sponsored-ad,ytd-ad-slot-renderer,ytd-banner-promo-renderer,ytd-promoted-sparkles-web-renderer,#player-ads,.ytp-ad-module,.ytp-ad-overlay-container{display:none!important;height:0!important;min-height:0!important;visibility:hidden!important;}';
(document.head||document.documentElement).appendChild(s);
})();";
    }
}
