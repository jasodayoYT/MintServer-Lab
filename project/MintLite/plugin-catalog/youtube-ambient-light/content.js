(function () {
  'use strict';

  var ROOT_ID = 'mint-youtube-ambient-light';
  var SAMPLE_WIDTH = 48;
  var SAMPLE_HEIGHT = 27;
  var SAMPLE_INTERVAL = 280;
  var DEFAULTS = {
    enabled: true,
    preset: 'natural',
    intensity: 80,
    spread: 100,
    blur: 52,
    saturation: 110,
    hideNative: true,
    smooth: true
  };
  var PRESETS = {
    soft: { intensity: 48, spread: 70, blur: 42, saturation: 95 },
    natural: { intensity: 80, spread: 100, blur: 52, saturation: 110 },
    immersive: { intensity: 132, spread: 150, blur: 72, saturation: 125 }
  };

  var settings = Object.assign({}, DEFAULTS);
  var root = null;
  var video = null;
  var player = null;
  var canvas = document.createElement('canvas');
  var context = canvas.getContext('2d', { willReadFrequently: true });
  var timer = 0;
  var raf = 0;
  var boundsRaf = 0;
  var observer = null;
  var lastSampleAt = 0;
  var videoEventHandlers = [];
  var warnedReadback = false;
  var videoReadbackBlocked = false;
  var destroyed = false;
  var boundEvents = [];

  canvas.width = SAMPLE_WIDTH;
  canvas.height = SAMPLE_HEIGHT;

  function listen(target, name, handler, options) {
    if (!target || !target.addEventListener) return;
    target.addEventListener(name, handler, options);
    boundEvents.push([target, name, handler, options]);
  }

  function clamp(value, min, max, fallback) {
    var n = Number(value);
    if (!Number.isFinite(n)) return fallback;
    return Math.max(min, Math.min(max, n));
  }

  function getPageVideo() {
    var videos = document.querySelectorAll('video.html5-main-video, #movie_player video, ytd-player video');
    for (var i = 0; i < videos.length; i++) {
      var candidate = videos[i];
      var rect = candidate.getBoundingClientRect();
      if (rect.width > 80 && rect.height > 45) return candidate;
    }
    return null;
  }

  function getPlayerElement(targetVideo) {
    if (!targetVideo) return null;
    return targetVideo.closest('#movie_player') ||
      targetVideo.closest('#player-container-inner') ||
      targetVideo.closest('#player-container-outer') ||
      targetVideo.parentElement;
  }

  function ensureRoot() {
    if (root && root.isConnected) return root;
    root = document.createElement('div');
    root.id = ROOT_ID;
    root.setAttribute('aria-hidden', 'true');
    root.innerHTML = '<div class="mint-ambient-edge mint-ambient-top"></div>' +
      '<div class="mint-ambient-edge mint-ambient-right"></div>' +
      '<div class="mint-ambient-edge mint-ambient-bottom"></div>' +
      '<div class="mint-ambient-edge mint-ambient-left"></div>';
    document.documentElement.appendChild(root);
    return root;
  }

  function hideNativeAmbient() {
    document.documentElement.classList.toggle('mint-ambient-hide-native', !!settings.hideNative);
  }

  function resetSampleCanvas() {
    // A cross-origin video can taint a canvas permanently. Reset its backing
    // store before trying YouTube's same-origin cinematic canvas as fallback.
    canvas.width = SAMPLE_WIDTH;
    canvas.height = SAMPLE_HEIGHT;
    context = canvas.getContext('2d', { willReadFrequently: true });
  }

  function readVideoPixels() {
    context.drawImage(video, 0, 0, SAMPLE_WIDTH, SAMPLE_HEIGHT);
    return context.getImageData(0, 0, SAMPLE_WIDTH, SAMPLE_HEIGHT).data;
  }

  function readNativeAmbientPixels() {
    var candidates = document.querySelectorAll('#cinematics canvas, #cinematics-container canvas, #cinematics-full-bleed-container canvas');
    var source = null;
    for (var i = 0; i < candidates.length; i++) {
      if (candidates[i].width > 2 && candidates[i].height > 2) { source = candidates[i]; break; }
    }
    if (!source) return null;
    resetSampleCanvas();
    context.drawImage(source, 0, 0, SAMPLE_WIDTH, SAMPLE_HEIGHT);
    return context.getImageData(0, 0, SAMPLE_WIDTH, SAMPLE_HEIGHT).data;
  }

  function setRootVisible(visible) {
    if (!root) return;
    root.classList.toggle('mint-ambient-visible', !!visible);
  }

  function updateStyleSettings() {
    if (!root) return;
    var spread = clamp(settings.spread, 40, 200, DEFAULTS.spread);
    var blur = clamp(settings.blur, 10, 120, DEFAULTS.blur);
    var intensity = clamp(settings.intensity, 0, 200, DEFAULTS.intensity);
    root.style.setProperty('--mint-ambient-spread', (42 + spread * 0.78) + 'px');
    root.style.setProperty('--mint-ambient-blur', blur + 'px');
    root.style.setProperty('--mint-ambient-opacity', String(Math.min(1, intensity / 100)));
    root.classList.toggle('mint-ambient-no-smooth', !settings.smooth);
  }

  function currentFullscreenElement() {
    return document.fullscreenElement || document.webkitFullscreenElement || null;
  }

  function updateBounds() {
    boundsRaf = 0;
    if (!root || !player || !player.isConnected) return;
    var rect = player.getBoundingClientRect();
    if (rect.width < 80 || rect.height < 45) {
      setRootVisible(false);
      return;
    }
    var fs = currentFullscreenElement();
    var desiredParent = fs || document.documentElement;
    if (root.parentElement !== desiredParent) desiredParent.appendChild(root);
    root.style.left = Math.round(rect.left) + 'px';
    root.style.top = Math.round(rect.top) + 'px';
    root.style.width = Math.round(rect.width) + 'px';
    root.style.height = Math.round(rect.height) + 'px';
  }

  function scheduleBounds() {
    if (boundsRaf) return;
    boundsRaf = window.requestAnimationFrame(updateBounds);
  }

  function rgbToHsl(r, g, b) {
    r /= 255; g /= 255; b /= 255;
    var max = Math.max(r, g, b), min = Math.min(r, g, b);
    var h = 0, s = 0, l = (max + min) / 2;
    if (max !== min) {
      var d = max - min;
      s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
      switch (max) {
        case r: h = (g - b) / d + (g < b ? 6 : 0); break;
        case g: h = (b - r) / d + 2; break;
        default: h = (r - g) / d + 4; break;
      }
      h /= 6;
    }
    return [h, s, l];
  }

  function hslToRgb(h, s, l) {
    var r, g, b;
    if (s === 0) {
      r = g = b = l;
    } else {
      var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
      var p = 2 * l - q;
      var hue = function (t) {
        if (t < 0) t += 1;
        if (t > 1) t -= 1;
        if (t < 1 / 6) return p + (q - p) * 6 * t;
        if (t < 1 / 2) return q;
        if (t < 2 / 3) return p + (q - p) * (2 / 3 - t) * 6;
        return p;
      };
      r = hue(h + 1 / 3); g = hue(h); b = hue(h - 1 / 3);
    }
    return [Math.round(r * 255), Math.round(g * 255), Math.round(b * 255)];
  }

  function averageEdge(data, edge) {
    var r = 0, g = 0, b = 0, count = 0;
    var stride = 4;
    var band = 3;
    for (var y = 0; y < SAMPLE_HEIGHT; y++) {
      for (var x = 0; x < SAMPLE_WIDTH; x++) {
        var include = edge === 'top' ? y < band :
          edge === 'bottom' ? y >= SAMPLE_HEIGHT - band :
          edge === 'left' ? x < band : x >= SAMPLE_WIDTH - band;
        if (!include) continue;
        var index = (y * SAMPLE_WIDTH + x) * stride;
        var alpha = data[index + 3] / 255;
        r += data[index] * alpha;
        g += data[index + 1] * alpha;
        b += data[index + 2] * alpha;
        count++;
      }
    }
    if (!count) return [0, 0, 0];
    r /= count; g /= count; b /= count;
    var hsl = rgbToHsl(r, g, b);
    hsl[1] = Math.max(0, Math.min(1, hsl[1] * clamp(settings.saturation, 0, 200, 100) / 100));
    var rgb = hslToRgb(hsl[0], hsl[1], hsl[2]);
    var brightness = clamp(settings.intensity, 0, 200, 100) / 100;
    return rgb.map(function (channel) { return Math.max(0, Math.min(255, Math.round(channel * brightness))); });
  }

  function toCssColor(rgb) {
    return 'rgb(' + rgb[0] + ' ' + rgb[1] + ' ' + rgb[2] + ')';
  }

  function warnUnavailable() {
    if (warnedReadback) return;
    warnedReadback = true;
    if (mint && mint.ui && typeof mint.ui.showToast === 'function') {
      mint.ui.showToast({ message: 'この動画は色を取得できないため、アンビエントライトを表示できません。', duration: 4500 });
    }
    if (mint && mint.debug && typeof mint.debug.warn === 'function') {
      mint.debug.warn('Video frame sampling is unavailable for this stream.');
    }
  }

  function sampleFrame() {
    if (destroyed || !settings.enabled || document.hidden || !video || video.paused || video.ended || video.readyState < 2) {
      setRootVisible(false);
      return;
    }
    var now = performance.now();
    if (now - lastSampleAt < SAMPLE_INTERVAL) return;
    lastSampleAt = now;
    try {
      var frame = null;
      if (!videoReadbackBlocked) {
        try {
          frame = readVideoPixels();
        } catch (videoReadError) {
          videoReadbackBlocked = true;
          resetSampleCanvas();
        }
      }
      if (!frame) frame = readNativeAmbientPixels();
      if (!frame) {
        setRootVisible(false);
        warnUnavailable();
        return;
      }
      var colors = {
        top: averageEdge(frame, 'top'),
        right: averageEdge(frame, 'right'),
        bottom: averageEdge(frame, 'bottom'),
        left: averageEdge(frame, 'left')
      };
      ensureRoot();
      root.style.setProperty('--mint-ambient-top', toCssColor(colors.top));
      root.style.setProperty('--mint-ambient-right', toCssColor(colors.right));
      root.style.setProperty('--mint-ambient-bottom', toCssColor(colors.bottom));
      root.style.setProperty('--mint-ambient-left', toCssColor(colors.left));
      updateStyleSettings();
      scheduleBounds();
      setRootVisible(true);
    } catch (error) {
      // Some protected streams disallow canvas readback. Do not alter playback
      // settings or attempt to bypass the browser's media protection.
      setRootVisible(false);
      warnUnavailable();
    }
  }

  function stopLoop() {
    if (timer) window.clearInterval(timer);
    if (raf) window.cancelAnimationFrame(raf);
    timer = 0;
    raf = 0;
  }

  function startLoop() {
    stopLoop();
    if (!settings.enabled || document.hidden || !video) {
      setRootVisible(false);
      return;
    }
    timer = window.setInterval(function () {
      if (!video || video.paused || video.ended || document.hidden) {
        stopLoop();
        setRootVisible(false);
        return;
      }
      sampleFrame();
    }, SAMPLE_INTERVAL);
    sampleFrame();
  }

  function onVideoLoaded() {
    videoReadbackBlocked = false;
    warnedReadback = false;
    onVideoStateChange();
  }

  function onVideoStateChange() {
    if (!video) return;
    if (video.paused || video.ended) {
      stopLoop();
      setRootVisible(false);
    } else {
      startLoop();
    }
  }

  function detachVideo() {
    if (!video) return;
    videoEventHandlers.forEach(function (entry) {
      entry[0].removeEventListener(entry[1], entry[2]);
    });
    videoEventHandlers = [];
    video = null;
    player = null;
  }

  function refreshVideo() {
    if (destroyed) return;
    var nextVideo = getPageVideo();
    if (nextVideo !== video) {
      detachVideo();
      video = nextVideo;
      videoReadbackBlocked = false;
      warnedReadback = false;
      if (!video) {
        stopLoop();
        setRootVisible(false);
        return;
      }
      player = getPlayerElement(video);
      ['play', 'pause', 'ended', 'emptied'].forEach(function (name) {
        video.addEventListener(name, onVideoStateChange);
        videoEventHandlers.push([video, name, onVideoStateChange]);
      });
      video.addEventListener('loadeddata', onVideoLoaded);
      videoEventHandlers.push([video, 'loadeddata', onVideoLoaded]);
      hideNativeAmbient();
      scheduleBounds();
      if (!video.paused) startLoop();
      else setRootVisible(false);
    } else if (video) {
      player = getPlayerElement(video);
      hideNativeAmbient();
      scheduleBounds();
      if (!video.paused && settings.enabled && !timer) startLoop();
      else if (video.paused) { stopLoop(); setRootVisible(false); }
    }
  }

  function applySettings(next) {
    if (next && typeof next === 'object') {
      settings = Object.assign({}, settings, next);
    }
    settings.intensity = clamp(settings.intensity, 0, 200, DEFAULTS.intensity);
    settings.spread = clamp(settings.spread, 40, 200, DEFAULTS.spread);
    settings.blur = clamp(settings.blur, 10, 120, DEFAULTS.blur);
    settings.saturation = clamp(settings.saturation, 0, 200, DEFAULTS.saturation);
    ensureRoot();
    updateStyleSettings();
    hideNativeAmbient();
    if (settings.enabled) {
      refreshVideo();
      if (video && !video.paused) startLoop();
    } else {
      stopLoop();
      setRootVisible(false);
    }
  }

  function onVisibilityChange() {
    if (document.hidden) {
      stopLoop();
      setRootVisible(false);
    } else {
      refreshVideo();
    }
  }

  function onFullscreenChange() {
    scheduleBounds();
    window.setTimeout(scheduleBounds, 80);
  }

  function observePlayer() {
    if (observer) observer.disconnect();
    var target = document.querySelector('ytd-player') || document.querySelector('#player');
    if (target && observer) {
      observer.observe(target, { childList: true, subtree: false });
    }
  }

  function onNavigate() {
    window.setTimeout(function () { refreshVideo(); observePlayer(); }, 250);
    window.setTimeout(function () { refreshVideo(); observePlayer(); }, 900);
  }

  async function initialize() {
    try {
      var stored = await mint.settings.get();
      applySettings(stored || {});
    } catch (error) {
      applySettings(DEFAULTS);
      if (mint && mint.debug && typeof mint.debug.warn === 'function') mint.debug.warn('Could not read plugin settings.');
    }

    if (mint && mint.settings && typeof mint.settings.onChanged === 'function') {
      mint.settings.onChanged(function (all) { applySettings(all || {}); });
    }

    if (mint && mint.action && typeof mint.action.onClicked === 'function') {
      mint.action.onClicked(async function () {
        var nextEnabled = !settings.enabled;
        try {
          await mint.settings.set('enabled', nextEnabled);
        } catch (error) {
          settings.enabled = nextEnabled;
          applySettings(settings);
        }
        if (mint.ui && typeof mint.ui.showToast === 'function') {
          mint.ui.showToast({ message: nextEnabled ? 'アンビエントライトをオンにしました' : 'アンビエントライトをオフにしました', duration: 1800 });
        }
      });
    }

    listen(document, 'visibilitychange', onVisibilityChange);
    listen(window, 'resize', scheduleBounds, { passive: true });
    listen(window, 'scroll', scheduleBounds, { passive: true });
    listen(document, 'fullscreenchange', onFullscreenChange);
    listen(document, 'webkitfullscreenchange', onFullscreenChange);
    listen(document, 'yt-navigate-finish', onNavigate);
    listen(document, 'yt-page-data-updated', onNavigate);
    listen(window, 'popstate', onNavigate);

    observer = new MutationObserver(function () {
      if (!video || !video.isConnected || getPageVideo() !== video) refreshVideo();
    });
    refreshVideo();
    observePlayer();
  }

  function cleanup() {
    if (destroyed) return;
    destroyed = true;
    stopLoop();
    if (boundsRaf) window.cancelAnimationFrame(boundsRaf);
    if (observer) observer.disconnect();
    detachVideo();
    boundEvents.forEach(function (entry) {
      entry[0].removeEventListener(entry[1], entry[2], entry[3]);
    });
    boundEvents = [];
    document.documentElement.classList.remove('mint-ambient-hide-native');
    if (root) root.remove();
    root = null;
  }

  initialize();
  if (mint && mint.plugin && typeof mint.plugin.onUnload === 'function') mint.plugin.onUnload(cleanup);
})();
