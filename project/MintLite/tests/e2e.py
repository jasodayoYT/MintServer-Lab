"""Windows 上で実際の MintLite.exe を動かす確認と性能測定 (CI用)。
使い方: python e2e.py <ラベル=exeパス> [...]
リモートデバッグ(WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS)でページを操作し、psutil で測る。
"""
import csv, ctypes, hashlib, json, os, shutil, statistics, subprocess, sys, threading, time, urllib.request, winreg
from ctypes import wintypes
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import psutil
import websocket

HTTP, DEBUG = 8765, 9333
BASE = "http://127.0.0.1:%d" % HTTP
DATA = os.path.join(os.environ["APPDATA"], "MintLite")
WEBVIEW_DATA = os.path.normcase(os.path.join(DATA, "WebView2", "EBWebView")).lower().replace("/", "\\\\")
hits = []  # (時刻, パス)
user32 = ctypes.windll.user32
# HWND is pointer-sized; ctypes defaults to a 32-bit int unless the return type is declared.
user32.GetForegroundWindow.restype = wintypes.HWND
user32.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
user32.GetWindowThreadProcessId.restype = wintypes.DWORD
user32.SetForegroundWindow.argtypes = [wintypes.HWND]
user32.SetForegroundWindow.restype = wintypes.BOOL
user32.BringWindowToTop.argtypes = [wintypes.HWND]
user32.BringWindowToTop.restype = wintypes.BOOL
user32.SetActiveWindow.argtypes = [wintypes.HWND]
user32.SetActiveWindow.restype = wintypes.HWND
user32.SetFocus.argtypes = [wintypes.HWND]
user32.SetFocus.restype = wintypes.HWND
user32.AttachThreadInput.argtypes = [wintypes.DWORD, wintypes.DWORD, wintypes.BOOL]
user32.AttachThreadInput.restype = wintypes.BOOL

PAGE = """<!doctype html><html lang="ja"><head><meta charset="utf-8"><title>page %(n)s</title></head><body>
<h1>テストページ %(n)s</h1>%(body)s
<script>setInterval(function(){fetch('/beacon?n=%(n)s',{cache:'no-store'})},1000);
function startAudio(){var a=new AudioContext(),o=a.createOscillator(),g=a.createGain();g.gain.value=0.05;o.connect(g);g.connect(a.destination);o.start();a.resume();return a.state}</script></body></html>"""


class H(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def do_GET(self):
        hits.append((time.time(), self.path))
        kind, body, extra = "text/html; charset=utf-8", b"ok", {}
        if self.path.startswith("/heavy"):
            tags = "".join('<script src="/asset?i=%d"></script>' % i for i in range(120))
            body = ("<!doctype html><meta charset=utf-8><title>heavy</title><body>" + tags +
                    "<script>var a=[];for(var i=0;i<400000;i++)a.push({i:i,s:'v'+i});"
                    "a.sort(function(x,y){return x.s<y.s?-1:1});fetch('/done?'+Math.random(),{cache:'no-store'})</script>").encode()
        elif self.path.startswith("/asset"):
            kind, extra = "text/javascript", {"Cache-Control": "max-age=3600"}
            body = ("window.__a=(window.__a||0)+1;/*" + "x" * 20000 + "*/").encode()
        elif self.path.startswith("/done"):
            pass
        elif self.path.startswith("/p?n="):
            n = self.path.split("=")[1]
            body = (PAGE % {"n": n, "body": "<p>本文の行です。</p>" * 300}).encode()
        elif self.path.startswith("/dl"):
            kind, body, extra = "application/octet-stream", b"x" * 200000, {"Content-Disposition": "attachment; filename=e2e.bin"}
        self.send_response(200)
        self.send_header("Content-Type", kind)
        self.send_header("Content-Length", str(len(body)))
        for k, v in extra.items():
            self.send_header(k, v)
        self.end_headers()
        self.wfile.write(body)


def count(path, since):
    return sum(1 for t, p in list(hits) if p == path and t >= since)


def wait_hit(path, since, timeout=40):
    end = time.time() + timeout
    while time.time() < end:
        for t, p in list(hits):
            if p == path and t >= since:
                return t - since
        time.sleep(0.05)
    return None


def targets():
    with urllib.request.urlopen("http://127.0.0.1:%d/json" % DEBUG, timeout=5) as r:
        return json.load(r)


def evaluate(url_end, expr, timeout=20):
    for _ in range(40):
        t = [x for x in targets() if x.get("type") == "page" and x.get("url", "").endswith(url_end)]
        if t:
            break
        time.sleep(0.5)
    else:
        raise RuntimeError("target not found: " + url_end)
    ws = websocket.create_connection(t[-1]["webSocketDebuggerUrl"], timeout=timeout, suppress_origin=True)
    try:
        ws.send(json.dumps({"id": 1, "method": "Runtime.evaluate",
                            "params": {"expression": expr, "userGesture": True, "awaitPromise": True, "returnByValue": True}}))
        while True:
            m = json.loads(ws.recv())
            if m.get("id") == 1:
                return m.get("result", {}).get("result", {}).get("value")
    finally:
        ws.close()


def tree(pid):
    """MintLite 本体と同じ WebView2 ユーザーデータを使う全プロセスを集計する。"""
    selected = {}
    try:
        root = psutil.Process(pid)
        selected[root.pid] = root
        for child in root.children(recursive=True):
            selected[child.pid] = child
    except psutil.Error:
        pass

    # WebView2 のブラウザプロセスは、起動方法によって MintLite.exe の
    # 子プロセスにならないことがある。親子関係だけでなく専用プロファイルでも特定する。
    for info in psutil.process_iter(["pid", "name", "cmdline"]):
        try:
            name = (info.info.get("name") or "").lower()
            if name != "msedgewebview2.exe":
                continue
            cmd = " ".join(info.info.get("cmdline") or []).lower().replace("/", "\\\\")
            if WEBVIEW_DATA not in cmd or "--webview-exe-name=mintlite.exe" not in cmd:
                continue
            browser = psutil.Process(info.info["pid"])
            selected[browser.pid] = browser
            for child in browser.children(recursive=True):
                selected[child.pid] = child
        except (psutil.Error, KeyError, TypeError):
            continue
    return list(selected.values())


def memory(pid):
    ws = pv = n = 0
    for p in tree(pid):
        try:
            m = p.memory_info()
            ws += m.rss
            pv += m.private
            n += 1
        except psutil.Error:
            pass
    return round(ws / 1048576), round(pv / 1048576), n


def private_ws(pid):
    """タスクマネージャーの「メモリ」に近い値(プライベートワーキングセット)の合計 MB"""
    total = 0
    for p in tree(pid):
        try:
            total += p.memory_full_info().uss
        except psutil.Error:
            pass
    return round(total / 1048576)


def screenshot(name):
    try:
        from PIL import ImageGrab
        os.makedirs("dist/screens", exist_ok=True)
        ImageGrab.grab().save("dist/screens/%s.png" % name)
    except Exception as ex:
        print("INFO screenshot failed: %r" % ex)


def window_checks(exe):
    checks = []
    reset_profile()
    proc, t0 = start(exe)
    wait_hit("/p?n=1", t0)
    time.sleep(3)
    wins = windows_of(proc.pid)
    if not wins:
        return [("window: found", False)]
    h = wins[0]
    user32.SetWindowPos.argtypes = [wintypes.HWND, wintypes.HWND, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_uint]
    user32.SendMessageW.argtypes = [wintypes.HWND, ctypes.c_uint, wintypes.WPARAM, wintypes.LPARAM]
    user32.SendMessageW.restype = ctypes.c_ssize_t
    user32.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]

    def size(w, hgt):
        user32.SetWindowPos(h, None, 40, 40, w, hgt, 0x0004)
        time.sleep(1.5)
        return evaluate("/p?n=1", "innerWidth")

    a, b = size(900, 600), size(700, 500)
    print("INFO page width 900->%s 700->%s" % (a, b))
    checks.append(("window: page follows resize", bool(a and b and a > b)))
    r = wintypes.RECT()
    user32.GetWindowRect(h, ctypes.byref(r))
    hit = lambda x, y: user32.SendMessageW(h, 0x0084, 0, ((y & 0xFFFF) << 16) | (x & 0xFFFF))
    mx, my = (r.left + r.right) // 2, (r.top + r.bottom) // 2
    got = [hit(r.left + 3, my), hit(r.right - 3, my), hit(mx, r.bottom - 3), hit(mx, r.top + 2), hit(r.right - 3, r.bottom - 3)]
    print("INFO hit test (left,right,bottom,top,corner): %s" % got)
    checks.append(("window: edges can be grabbed for resize", got == [10, 11, 15, 12, 17]))
    size(1024, 720)
    screenshot("window")
    # 最大化ボタン: Windows に最大化ボタンとして伝わり(スナップ レイアウトの条件)、押すと最大化する
    user32.ClientToScreen.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.POINT)]
    cr = wintypes.RECT()
    user32.GetClientRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
    user32.GetClientRect(h, ctypes.byref(cr))
    scale = user32.GetDpiForWindow(h) / 96.0
    pt = wintypes.POINT(cr.right - int(72 * scale), int(16 * scale))
    user32.ClientToScreen(h, ctypes.byref(pt))
    code = hit(pt.x, pt.y)
    print("INFO maximize button hit test: %s" % code)
    checks.append(("window: maximize button reports HTMAXBUTTON", code == 9))
    user32.SendMessageW(h, 0x00A1, 9, 0)
    user32.SendMessageW(h, 0x00A2, 9, 0)
    time.sleep(1)
    checks.append(("window: maximize button click maximizes", bool(user32.IsZoomed(h))))
    user32.ShowWindow(h, 9)
    time.sleep(1)
    user32.ShowWindow(h, 3)
    time.sleep(2)
    screenshot("maximized")
    open_tab("/p?n=1", "https://mint.example/settings.html#perf")
    time.sleep(3)
    screenshot("settings")
    open_tab("settings.html#perf", "https://mint.example/newtab.html")
    time.sleep(4)
    screenshot("newtab")
    stop(proc)
    return checks


def wait_done(since, timeout=60):
    end = time.time() + timeout
    while time.time() < end:
        for t, p in list(hits):
            if p.startswith("/done?") and t >= since:
                return round(t - since, 2)
        time.sleep(0.02)
    return None


def load_info(label, exe, **extra):
    newtab = []
    """参考値: スクリプトの多いローカルページの表示にかかる時間(初回と2回目)。合否にしない。"""
    first, second, cross, mem = [], [], [], []
    for _ in range(3):
        reset_profile()
        path = os.path.join(DATA, "settings.json")
        with open(path, encoding="utf-8") as f:
            s = json.load(f)
        s.update(extra)
        with open(path, "w", encoding="utf-8") as f:
            json.dump(s, f)
        proc, t0 = start(exe)
        try:
            wait_hit("/p?n=1", t0)
            time.sleep(4)
            t = time.time()
            evaluate("/p?n=1", "location.href='/heavy';1")
            first.append(wait_done(t))
            time.sleep(3)
            t = time.time()
            evaluate("/heavy", "location.href='/heavy?again';1")
            second.append(wait_done(t))
            time.sleep(3)
            t = time.time()
            evaluate("/heavy?again", "location.href='http://localhost:%d/heavy?cross';1" % HTTP)  # 別のサイトへの移動
            cross.append(wait_done(t))
            time.sleep(3)
            mem.append(memory(proc.pid)[1])
            # 新しいタブ(内部ページ)の表示にかかる時間
            evaluate("/heavy?cross", "location.href=%s;1" % json.dumps(internal("https://mint.example/newtab.html")))
            time.sleep(6)
            newtab.append(evaluate("/newtab.html", "Math.round(performance.getEntriesByType('navigation')[0].duration)"))
        except Exception as ex:
            print("INFO load %s not measured: %r" % (label, ex))
        finally:
            stop(proc)
    med = lambda v: statistics.median([x for x in v if x is not None]) if any(x is not None for x in v) else None
    print("INFO load %s first=%ss second=%ss other-site=%ss private=%sMB newtab=%sms %s" % (label, med(first), med(second), med(cross), med(mem), med(newtab), newtab))


def youtube_info(label, exe):
    """参考値。CI の仮想マシンは描画が CPU のみで、YouTube 側が再生を拒むこともあるため合否にしない。"""
    reset_profile(block=True)
    path = os.path.join(DATA, "settings.json")
    with open(path, encoding="utf-8") as f:
        s = json.load(f)
    s["Tabs"] = [{"Url": "https://www.youtube.com/watch?v=aqz-KE-bpKQ", "Title": "yt", "Pinned": False}]
    with open(path, "w", encoding="utf-8") as f:
        json.dump(s, f)
    proc, _ = start(exe)
    try:
        time.sleep(15)
        q = "(function(){var v=document.querySelector('video');if(!v)return 'no video';v.muted=true;v.play();return [Math.round(v.currentTime),v.videoHeight,v.paused].join()})()"
        url = "watch?v=aqz-KE-bpKQ"
        evaluate(url, q)
        time.sleep(90)
        print("INFO youtube %s state(time,height,paused)=%s privateWS=%dMB" % (label, evaluate(url, q), private_ws(proc.pid)))
    except Exception as ex:
        print("INFO youtube %s not measured: %r" % (label, ex))
    finally:
        stop(proc)


def cpu_times(pid):
    out = {}
    for p in tree(pid):
        try:
            c = p.cpu_times()
            out[p.pid] = c.user + c.system
        except psutil.Error:
            pass
    return out


def cpu_percent(pid, seconds):
    """1コアを100%とした、期間中の平均CPU使用率"""
    a = cpu_times(pid)
    time.sleep(seconds)
    b = cpu_times(pid)
    return round(sum(max(0, v - a.get(k, 0)) for k, v in b.items()) * 100 / seconds, 2)


def windows_of(pid):
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def cb(h, _):
        p = wintypes.DWORD()
        user32.GetWindowThreadProcessId(h, ctypes.byref(p))
        buf = ctypes.create_unicode_buffer(300)
        user32.GetWindowTextW(h, buf, 300)
        if p.value == pid and user32.IsWindowVisible(h) and any(n in buf.value for n in ("Tsubame", "MintLite")):
            found.append(h)
        return True

    user32.EnumWindows(cb, 0)
    return found


def handle_value(hwnd):
    return hwnd.value if hasattr(hwnd, "value") else int(hwnd or 0)


def ctrl_key(hwnd, vk, shift=False):
    """Activate the real app window before sending a shortcut; fail clearly if focus was denied."""
    user32.ShowWindow(hwnd, 9)  # SW_RESTORE
    user32.BringWindowToTop(hwnd)
    user32.SetForegroundWindow(hwnd)

    # A foreground transition can be blocked when the CI runner changes input threads.
    # Temporarily attach the test thread to the foreground and target window threads.
    kernel32 = ctypes.windll.kernel32
    current_tid = kernel32.GetCurrentThreadId()
    foreground = user32.GetForegroundWindow()
    foreground_tid = user32.GetWindowThreadProcessId(foreground, None) if handle_value(foreground) else 0
    target_tid = user32.GetWindowThreadProcessId(hwnd, None)
    attached = []
    try:
        for tid in (foreground_tid, target_tid):
            if tid and tid != current_tid and tid not in attached:
                if user32.AttachThreadInput(current_tid, tid, True):
                    attached.append(tid)
        user32.BringWindowToTop(hwnd)
        user32.SetActiveWindow(hwnd)
        user32.SetFocus(hwnd)
        user32.SetForegroundWindow(hwnd)
    finally:
        for tid in reversed(attached):
            user32.AttachThreadInput(current_tid, tid, False)

    deadline = time.time() + 3
    while time.time() < deadline and handle_value(user32.GetForegroundWindow()) != handle_value(hwnd):
        user32.SetForegroundWindow(hwnd)
        time.sleep(0.05)
    foreground = user32.GetForegroundWindow()
    if handle_value(foreground) != handle_value(hwnd):
        raise RuntimeError("cannot activate MintLite window before Ctrl+%s (foreground hwnd=%s)" % (vk, handle_value(foreground)))

    time.sleep(0.15)
    user32.keybd_event(0x11, 0, 0, 0)  # Ctrl down
    time.sleep(0.05)
    if shift:
        user32.keybd_event(0x10, 0, 0, 0)
    user32.keybd_event(vk, 0, 0, 0)
    time.sleep(0.05)
    user32.keybd_event(vk, 0, 2, 0)
    if shift:
        user32.keybd_event(0x10, 0, 2, 0)
    time.sleep(0.05)
    user32.keybd_event(0x11, 0, 2, 0)  # Ctrl up
    time.sleep(0.15)


def reset_profile(block=True, plugins=False):
    for _ in range(20):
        shutil.rmtree(DATA, ignore_errors=True)
        if not os.path.exists(DATA):
            break
        time.sleep(0.5)
    os.makedirs(DATA, exist_ok=True)
    s = {"Ver": 7, "CheckUpdates": False, "Restore": True, "Block": block, "SuggestGoogle": False,
         "Tabs": [{"Url": BASE + "/p?n=1", "Title": "p1", "Pinned": False}], "Active": 0}
    with open(os.path.join(DATA, "settings.json"), "w", encoding="utf-8") as f:
        json.dump(s, f)
    if plugins:
        for name, enabled in (("on", True), ("off", False)):
            d = os.path.join(DATA, "plugins", name)
            os.makedirs(d)
            with open(os.path.join(d, "manifest.json"), "w") as f:
                json.dump({"id": name, "name": name, "enabled": enabled, "matches": ["*://*/*"], "js": ["c.js", "../evil.js"]}, f)
            with open(os.path.join(d, "c.js"), "w") as f:
                f.write("document.documentElement.setAttribute('data-%s','1')" % name)
        with open(os.path.join(DATA, "plugins", "evil.js"), "w") as f:
            f.write("document.documentElement.setAttribute('data-evil','1')")


OLD_EXES = set()  # 2.9.0 以前: 内部ページのホスト名が mint.local
CURRENT_EXE = [""]


def internal(url):
    return url.replace("https://mint.example/", "https://mint." + "local/") if CURRENT_EXE[0] in OLD_EXES else url


def start(exe, *args):
    CURRENT_EXE[0] = exe
    t0 = time.time()
    return subprocess.Popen([exe] + list(args), cwd=os.path.dirname(exe)), t0


def stop(proc):
    """ウィンドウを閉じて、全プロセスが終わるまで待つ。正常に終われば True"""
    procs = tree(proc.pid)
    for h in windows_of(proc.pid):
        user32.PostMessageW(h, 0x0010, 0, 0)
    ok = True
    try:
        proc.wait(20)
    except subprocess.TimeoutExpired:
        ok = False
    _, alive = psutil.wait_procs(procs, timeout=15)
    for p in alive:
        try:
            p.kill()
        except psutil.Error:
            pass
    time.sleep(2)
    return ok and not alive


def open_tab(current, url, wait_path=None):
    t = time.time()
    evaluate(current, "window.open(%s);1" % json.dumps(internal(url)))
    if wait_path:
        return wait_hit(wait_path, t)
    time.sleep(3)


def scenario(label, exe):
    r, checks = {}, []
    reset_profile()
    proc, t0 = start(exe)
    r["startup_s"] = round(wait_hit("/p?n=1", t0) or -1, 2)
    time.sleep(10)
    cur = "/p?n=1"
    peak = 0.0
    for i in range(2, 11):
        ok = open_tab(cur, BASE + "/p?n=%d" % i, "/p?n=%d" % i)
        checks.append(("tab %d open" % i, ok is not None))
        cur = "/p?n=%d" % i
        peak = max(peak, cpu_percent(proc.pid, 1))
        if i == 5:
            time.sleep(8)
            r["cpu_normal_5tabs_pct"] = cpu_percent(proc.pid, 15)
            r["ws_5tabs_mb"], r["private_5tabs_mb"], r["procs_5tabs"] = memory(proc.pid)
    r["cpu_peak_opening_pct"] = peak
    time.sleep(8)
    r["ws_10tabs_mb"], r["private_10tabs_mb"], r["procs_10tabs"] = memory(proc.pid)
    time.sleep(50)
    r["cpu_idle_10tabs_pct"] = cpu_percent(proc.pid, 30)
    r["ws_10tabs_idle_mb"], r["private_10tabs_idle_mb"], _ = memory(proc.pid)
    r["taskmgr_10tabs_idle_mb"] = private_ws(proc.pid)
    since = time.time() - 8
    suspended = sum(1 for i in range(1, 10) if count("/beacon?n=%d" % i, since) == 0)
    r["background_tabs_stopped"] = suspended
    checks.append(("background tabs suspended (9)", suspended == 9))
    checks.append(("active tab keeps running", count("/beacon?n=10", since) > 0))
    wins = windows_of(proc.pid)
    checks.append(("main window found", bool(wins)))
    if wins:
        user32.ShowWindow(wins[0], 6)
        time.sleep(10)
        r["cpu_minimized_pct"] = cpu_percent(proc.pid, 20)
        r["ws_minimized_mb"], r["private_minimized_mb"], _ = memory(proc.pid)
        t = time.time()
        user32.ShowWindow(wins[0], 9)
        back = wait_hit("/beacon?n=10", t, 15)
        r["restore_first_beacon_s"] = round(back, 2) if back is not None else ""
        checks.append(("restore from minimized", back is not None))
        t = time.time()
        ctrl_key(wins[0], 0x31)  # Ctrl+1
        back = wait_hit("/beacon?n=1", t, 15)
        r["switch_to_suspended_first_beacon_s"] = round(back, 2) if back is not None else ""
        checks.append(("resume suspended tab (Ctrl+1)", back is not None))
    checks.append(("clean exit, no leftover process", stop(proc)))
    with open(os.path.join(DATA, "settings.json"), encoding="utf-8-sig") as f:
        saved = json.load(f)
        checks.append(("session saved (10 tabs)", len(saved.get("Tabs", [])) == 10))
        checks.append(("Ctrl+1 selected first tab", saved.get("Active") == 0))
    proc, t0 = start(exe)
    checks.append(("restart restores session", wait_hit("/p?n=1", t0) is not None or wait_hit("/p?n=10", t0, 5) is not None))
    time.sleep(3)
    stop(proc)
    return r, checks


def features(exe):
    checks = []
    reset_profile(plugins=True)
    settings_path = os.path.join(DATA, "settings.json")
    with open(settings_path, encoding="utf-8") as f:
        s = json.load(f)
    s["SidePanelUrl"] = BASE + "/p?n=side"
    with open(settings_path, "w", encoding="utf-8") as f:
        json.dump(s, f)
    proc, t0 = start(exe)
    wait_hit("/p?n=1", t0)
    time.sleep(4)
    cmd = []
    for p in tree(proc.pid):
        try:
            c = " ".join(p.cmdline())
            if "msedgewebview2" in p.name().lower() and "--type=" not in c:
                cmd.append(c)
        except psutil.Error:
            pass
    line = cmd[0] if cmd else ""
    print("INFO browser args: " + line[line.find(" --"):][:1500])
    checks.append(("browser args readable", bool(line)))
    checks.append(("SmartScreen is not disabled", "msSmartScreenProtection" not in line))
    checks.append(("JS execution is not forced into memory-first mode", "--optimize-for-size" not in line))
    checks.append(("audio MSE buffer uses Chromium default", "--mse-audio-buffer-size-limit-mb" not in line))
    checks.append(("video MSE buffer remains capped", "--mse-video-buffer-size-limit-mb=96" in line))
    checks.append(("autoplay needs one interaction per page", "--autoplay-policy=document-user-activation-required" in line))
    attr = lambda a: evaluate("/p?n=1", "document.documentElement.getAttribute('data-%s')" % a)
    checks.append(("plugin: enabled one runs", attr("on") == "1"))
    checks.append(("plugin: disabled one does not run", attr("off") is None))
    checks.append(("plugin: ../ outside folder rejected", attr("evil") is None))
    status = evaluate("/p?n=1", "fetch('/pagead/x',{cache:'no-store'}).then(r=>r.status)")
    checks.append(("adblock ON blocks /pagead/", status == 403))
    t = time.time()
    evaluate("/p?n=1", "location.href='/dl';1")
    checks.append(("download starts", wait_hit("/dl", t) is not None))
    time.sleep(3)
    open_tab("/p?n=1", "https://mint.example/downloads.html")
    text = evaluate("/downloads.html", "document.getElementById('list').textContent")
    checks.append(("downloads page shows completed item", "完了" in (text or "") and "e2e" in (text or "")))
    open_tab("/downloads.html", "https://mint.example/tasks.html")
    n = evaluate("/tasks.html", "document.querySelectorAll('#list .item').length")
    checks.append(("tasks page lists tabs", n == 3))
    mem_values = []
    memory_deadline = time.time() + 10
    while time.time() < memory_deadline:
        mem = evaluate("/tasks.html", "document.getElementById('mem').textContent+'/'+document.getElementById('priv').textContent")
        mem_values = (mem or "").split("/", 1)
        if len(mem_values) == 2 and all(value.strip() and value.strip() != "-" for value in mem_values):
            break
        time.sleep(0.25)
    checks.append(("tasks page shows memory", len(mem_values) == 2 and all(value.strip() and value.strip() != "-" for value in mem_values)))
    open_tab("/tasks.html", BASE + "/p?n=2", "/p?n=2")
    open_tab("/p?n=2", "https://mint.example/settings.html")
    checks.append(("settings page loads", (evaluate("/settings.html", "document.body.textContent.length") or 0) > 200))
    # 起動中に別のアプリからリンクを開くと、今のウィンドウの新しいタブに入る
    t = time.time()
    second = subprocess.Popen([exe, BASE + "/p?n=8"], cwd=os.path.dirname(exe))
    try:
        second.wait(20)
        handed = True
    except subprocess.TimeoutExpired:
        second.kill()
        handed = False
    checks.append(("second launch hands the link over and exits", handed))
    checks.append(("handed link opens in the running window", wait_hit("/p?n=8", t) is not None))
    # サイドパネル(Ctrl+Shift+E)に保存したページが開き、動き続ける
    try:
        time.sleep(2)
        t = time.time()
        ctrl_key(windows_of(proc.pid)[0], 0x45, shift=True)
        checks.append(("side panel opens its page", wait_hit("/p?n=side", t) is not None))
        time.sleep(3)
        checks.append(("side panel keeps running", count("/beacon?n=side", time.time() - 3) > 0))
    except Exception as ex:
        checks.append(("side panel: %r" % ex, False))
    stop(proc)

    reset_profile(block=False)
    proc, t0 = start(exe)
    wait_hit("/p?n=1", t0)
    time.sleep(4)
    status = evaluate("/p?n=1", "fetch('/pagead/x',{cache:'no-store'}).then(r=>r.status)")
    checks.append(("adblock OFF lets it through", status == 200))
    # 音を出すタブ: 裏に回しても止まらないこと(CI には音声装置がない場合があるので参考値)
    print("INFO audio context: %s" % evaluate("/p?n=1", "startAudio()"))
    time.sleep(3)
    open_tab("/p?n=1", BASE + "/p?n=2", "/p?n=2")
    time.sleep(60)
    alive = count("/beacon?n=1", time.time() - 8) > 0
    print("INFO background audio tab still running after 60s: %s" % alive)
    stop(proc)

    reset_profile()
    t = time.time()
    proc, _ = start(exe, "--inprivate", BASE + "/p?n=7")
    checks.append(("private window loads page", wait_hit("/p?n=7", t) is not None))
    time.sleep(3)
    stop(proc)
    checks.append(("private window saves no history", not os.path.exists(os.path.join(DATA, "history.json"))))
    return checks


API_CONTENT = r"""
(async function(){
  var out={};
  async function t(name,fn){try{out[name]=await fn()}catch(e){out[name]='ERR:'+(e.code||e.message)}}
  var id=(await mint.plugin.getManifest()).id;
  await t('storage',async function(){await mint.storage.local.set({v:id});return (await mint.storage.local.get('v')).v});
  if(id==='apia'){
    await t('setting',async function(){await mint.settings.set('n',99);return await mint.settings.get('n')});
    await t('current',async function(){var c=await mint.tabs.getCurrent();return typeof c.id+':'+(c.url?'url':'nourl')});
    await t('noperm',function(){return mint.tabs.query({})});
    await t('unimpl',function(){return mint.bookmarks.nothing()});
    await t('msg',function(){return mint.runtime.sendMessage({x:2})});
    await t('state',async function(){return (await mint.plugin.getState()).id});
    await t('bookmarks',async function(){await mint.bookmarks.create({url:'https://example.com/plugin-test',title:'t'});return (await mint.bookmarks.search('plugin-test')).length});
    await t('history',async function(){return Array.isArray(await mint.history.search({}))});
    await t('command',async function(){await mint.commands.register({name:'k',shortcut:'Alt+Shift+K'});return (await mint.commands.getAll()).length});
    await t('menu',function(){return mint.contextMenus.create({id:'m',title:'test',contexts:['page']})});
    await t('toast',function(){return mint.ui.showToast({message:'hello'})});
    await t('net',async function(){await mint.network.setBlockRules(['/blocked-by-plugin']);return (await fetch('/blocked-by-plugin')).status});
  }else{
    await t('nobm',function(){return mint.bookmarks.getAll()});
  }
  document.documentElement.setAttribute('data-'+id,JSON.stringify(out));
})();
"""
API_BACKGROUND = "mint.runtime.onMessage(async function(m){await mint.alarms.create('a',{delayInMinutes:0.5});return m.x*21});" \
    "mint.alarms.onAlarm(async function(){await mint.storage.local.set({alarm:1})});"


def api_plugins():
    reset_profile(block=False)
    grants = {}
    for pid, perms in (("apia", ["storage", "alarms", "bookmarks", "history", "network"]), ("apib", ["storage"]), ("apinogrant", ["storage"])):
        d = os.path.join(DATA, "plugins", pid)
        os.makedirs(d)
        m = {"id": pid, "name": pid, "apiVersion": 1, "enabled": True, "matches": ["*://*/*"], "js": ["c.js"],
             "permissions": perms, "settings": [{"key": "n", "type": "number", "default": 1, "min": 0, "max": 10}]}
        if pid == "apia":
            m["background"] = "b.js"
            with open(os.path.join(d, "b.js"), "w") as f:
                f.write(API_BACKGROUND)
        with open(os.path.join(d, "manifest.json"), "w") as f:
            json.dump(m, f)
        with open(os.path.join(d, "c.js"), "w") as f:
            f.write(API_CONTENT)
        if pid != "apinogrant":
            grants[pid] = perms
    with open(os.path.join(DATA, "plugin-grants.json"), "w") as f:
        json.dump(grants, f)


def catalog_checks():
    """配布一覧の SHA-256 がリポジトリのファイルと一致すること(ずれると利用者が追加できない)"""
    root = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "plugin-catalog")
    checks = []
    with open(os.path.join(root, "index.json"), encoding="utf-8") as f:
        items = json.load(f)
    for item in items:
        ok = True
        for entry in item["files"]:
            with open(os.path.join(root, item["id"], entry["path"]), "rb") as f:
                ok = ok and hashlib.sha256(f.read()).hexdigest() == entry["sha256"]
        checks.append(("catalog hashes: " + item["id"], ok))
    return checks


def settings_page_checks(exe):
    """プラグイン独自の設定画面で settingsScript が動くこと"""
    reset_profile(block=False)
    root = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "plugin-catalog")
    d = os.path.join(DATA, "plugins", "page-stats")
    shutil.copytree(os.path.join(root, "page-stats"), d)
    with open(os.path.join(d, "manifest.json"), encoding="utf-8") as f:
        m = json.load(f)
    m["enabled"] = True
    with open(os.path.join(d, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(m, f)
    with open(os.path.join(DATA, "plugin-grants.json"), "w") as f:
        json.dump({"page-stats": ["storage"]}, f)
    proc, t0 = start(exe)
    checks = []
    try:
        wait_hit("/p?n=1", t0)
        time.sleep(4)
        evaluate("/p?n=1", "location.href='https://page-stats.mintplugin.example/settings.html';1")
        time.sleep(5)
        got = evaluate("/settings.html", "document.documentElement.getAttribute('data-ready')+':'+document.getElementById('speed').value+':'+typeof window.mint")
        print("INFO plugin settings page: %s" % got)
        checks.append(("plugin settings page runs its script (page itself has no mint)", got == "1:500:undefined"))
    except Exception as ex:
        print("INFO plugin settings page error: %r" % ex)
        checks.append(("plugin settings page runs its script (page itself has no mint)", False))
    finally:
        stop(proc)
    return checks


def api_checks(exe):
    checks = []
    api_plugins()
    proc, t0 = start(exe)
    wait_hit("/p?n=1", t0)
    attr = lambda a: evaluate("/p?n=1", "document.documentElement.getAttribute('data-%s')" % a)
    a = b = None
    for _ in range(40):
        a, b = attr("apia"), attr("apib")
        if a and b:
            break
        time.sleep(0.5)
    print("INFO api results: %s / %s" % (a, b))
    a, b = json.loads(a or "{}"), json.loads(b or "{}")
    checks.append(("api: storage isolated per plugin", a.get("storage") == "apia" and b.get("storage") == "apib"))
    checks.append(("api: setting is clamped", a.get("setting") == 10))
    checks.append(("api: getCurrent hides url without permission", a.get("current") == "number:nourl"))
    checks.append(("api: tabs.query denied without permission", a.get("noperm") == "ERR:PERMISSION_DENIED"))
    checks.append(("api: unimplemented is reported", a.get("unimpl") == "ERR:NOT_IMPLEMENTED"))
    checks.append(("api: background answers message", a.get("msg") == 42))
    checks.append(("api: plugin.getState", a.get("state") == "apia"))
    checks.append(("api: bookmarks create and search", a.get("bookmarks") == 1))
    checks.append(("api: bookmarks denied without permission", b.get("nobm") == "ERR:PERMISSION_DENIED"))
    checks.append(("api: history, command, menu, toast", a.get("history") is True and a.get("command") == 1 and a.get("menu") is True and a.get("toast") is True))
    checks.append(("api: network rule blocks a request", a.get("net") == 403))
    checks.append(("api: not approved plugin does not run", attr("apinogrant") is None))
    seen = evaluate("/p?n=1", "typeof window.mint+','+typeof window.__mintCall+','+typeof window.__mintReply")
    checks.append(("api: web page cannot see the API", seen == "undefined,undefined,undefined"))
    time.sleep(40)
    data = os.path.join(DATA, "plugin-data", "apia.storage.json")
    checks.append(("api: alarm fires in background", os.path.exists(data) and "alarm" in open(data, encoding="utf-8-sig").read()))
    stop(proc)

    reset_profile()
    with open(os.path.join(DATA, "settings.json"), encoding="utf-8") as f:
        s = json.load(f)
    s["DevMode"] = True
    with open(os.path.join(DATA, "settings.json"), "w", encoding="utf-8") as f:
        json.dump(s, f)
    proc, t0 = start(exe)
    wait_hit("/p?n=1", t0)
    time.sleep(3)
    open_tab("/p?n=1", "https://mint.example/dev.html")
    time.sleep(3)
    n = evaluate("/dev.html", "document.getElementById('main').textContent.length")
    checks.append(("developer page shows data", (n or 0) > 100))
    stop(proc)
    return checks


def debug_policy():
    """CI は管理者権限で動くため、環境変数は WebView2 に無視される。端末全体のポリシーで指定する(CI専用)。"""
    key = r"SOFTWARE\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments"
    with winreg.CreateKeyEx(winreg.HKEY_LOCAL_MACHINE, key, 0, winreg.KEY_SET_VALUE) as k:
        winreg.SetValueEx(k, "MintLite.exe", 0, winreg.REG_SZ, "--remote-debugging-port=%d --remote-allow-origins=*" % DEBUG)


def main():
    debug_policy()
    server = ThreadingHTTPServer(("127.0.0.1", HTTP), H)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    builds = [a.split("=", 1) for a in sys.argv[1:]]
    failed = False
    runs = {label: [] for label, _ in builds}
    for label, exe in builds:
        if tuple(int(x) for x in label.split(".")) <= (2, 9, 0):
            OLD_EXES.add(os.path.abspath(exe))
    for i in range(3):  # 版を交互に測って、実行順の偏りを減らす
        for label, exe in builds:
            exe = os.path.abspath(exe)
            try:
                r, checks = scenario(label, exe)
            except Exception as ex:
                r, checks = {}, [("scenario finished: %r" % ex, False)]
                subprocess.run("taskkill /F /T /IM MintLite.exe", shell=True, capture_output=True)
            runs[label].append(r)
            print("RUN %s #%d %s" % (label, i + 1, json.dumps(r)))
            for name, ok in checks:
                if not ok:
                    print("%s %s: %s" % ("FAIL" if label == builds[-1][0] else "INFO(old) NG", label, name))
                    failed = failed or label == builds[-1][0]
            if i == 0:
                print("CHECKS %s: %d/%d passed" % (label, sum(ok for _, ok in checks), len(checks)))
    try:
        for name, ok in features(os.path.abspath(builds[-1][1])):
            print("%s %s" % ("PASS" if ok else "FAIL", name))
            failed = failed or not ok
    except Exception as ex:
        print("FAIL features: %r" % ex)
        failed = True
    try:
        for name, ok in api_checks(os.path.abspath(builds[-1][1])):
            print("%s %s" % ("PASS" if ok else "FAIL", name))
            failed = failed or not ok
    except Exception as ex:
        print("FAIL api checks: %r" % ex)
        failed = True
    try:
        for name, ok in catalog_checks() + settings_page_checks(os.path.abspath(builds[-1][1])):
            print("%s %s" % ("PASS" if ok else "FAIL", name))
            failed = failed or not ok
    except Exception as ex:
        print("FAIL plugin page / catalog checks: %r" % ex)
        failed = True
    try:
        for name, ok in window_checks(os.path.abspath(builds[-1][1])):
            print("%s %s" % ("PASS" if ok else "FAIL", name))
            failed = failed or not ok
    except Exception as ex:
        print("FAIL window checks: %r" % ex)
        failed = True
    for label, exe in builds:
        load_info(label, os.path.abspath(exe))
    load_info(builds[-1][0] + " (JsSizeFirst=on)", os.path.abspath(builds[-1][1]), JsSizeFirst=True, Ver=9)
    for label, exe in builds:
        youtube_info(label, os.path.abspath(exe))
    keys = []
    for label in runs:
        for r in runs[label]:
            keys += [k for k in r if k not in keys]
    with open("perf.csv", "w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["metric"] + [l for l, _ in builds] + [l + "_runs" for l, _ in builds])
        for k in keys:
            vals = {l: [r[k] for r in runs[l] if r.get(k, "") != ""] for l, _ in builds}
            w.writerow([k] + [statistics.median(vals[l]) if vals[l] else "未測定" for l, _ in builds]
                       + [" ".join(str(v) for v in vals[l]) for l, _ in builds])
    print("=== perf.csv ===")
    print(open("perf.csv", encoding="utf-8", errors="replace").read())
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
