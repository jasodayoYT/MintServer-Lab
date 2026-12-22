(function () {
  'use strict';

  const INSTANCE_KEY = '__mintYoutubePlaybackAssistantV1';
  if (window[INSTANCE_KEY]) return;

  const state = {
    settings: { skipAds: true, autoContinue: true, autoStopMinutes: 0 },
    bodyObserver: null,
    playerObserver: null,
    popupObserver: null,
    playerRoot: null,
    popupRoot: null,
    video: null,
    videoKey: '',
    playedSeconds: 0,
    lastTickAt: 0,
    stopTimer: null,
    stoppedByPlugin: false,
    actionTimer: null,
    lastSkipButton: null,
    lastSkipAt: 0,
    skipVerifyTimer: null,
    listeners: []
  };

  window[INSTANCE_KEY] = state;

  function log(level, message) {
    try {
      const fn = level === 'warn' ? mint.debug.warn : mint.debug.log;
      Promise.resolve(fn.call(mint.debug, '[YouTube再生サポート] ' + message)).catch(function () {});
    } catch (_) {}
  }

  function addListener(target, name, handler, options) {
    target.addEventListener(name, handler, options);
    state.listeners.push(function () { target.removeEventListener(name, handler, options); });
  }

  function isVisible(element) {
    if (!element || !element.isConnected) return false;
    if (element.disabled || element.getAttribute('aria-disabled') === 'true') return false;
    const style = getComputedStyle(element);
    if (style.display === 'none' || style.visibility === 'hidden' || Number(style.opacity) === 0) return false;
    return element.getClientRects().length > 0;
  }

  function playerElement() {
    return document.querySelector('#movie_player.html5-video-player') ||
      document.querySelector('.html5-video-player');
  }

  function isAdShowing() {
    const player = playerElement();
    if (!player) return false;
    if (player.classList.contains('ad-showing')) return true;
    const overlays = player.querySelectorAll('.ytp-ad-player-overlay, .ytp-ad-preview-container');
    for (const overlay of overlays) {
      if (isVisible(overlay)) return true;
    }
    return false;
  }

  function findSkipButton() {
    const player = playerElement();
    if (!player) return null;
    const selectors = [
      'button.ytp-ad-skip-button',
      'button.ytp-ad-skip-button-modern',
      'button.ytp-skip-ad-button',
      '.ytp-ad-skip-button-container button',
      '.ytp-ad-skip-button-container [role="button"]',
      'button[aria-label*="Skip ad" i]',
      'button[aria-label*="広告をスキップ"]'
    ];
    for (const selector of selectors) {
      let nodes;
      try { nodes = player.querySelectorAll(selector); } catch (_) { continue; }
      for (const node of nodes) {
        if (isVisible(node)) return node;
      }
    }
    return null;
  }

  function trySkipAd() {
    if (!state.settings.skipAds || !isAdShowing()) return;
    const button = findSkipButton();
    if (!button) return;

    const now = Date.now();
    if (button === state.lastSkipButton && now - state.lastSkipAt < 2500) return;
    if (now - state.lastSkipAt < 600) return;

    state.lastSkipButton = button;
    state.lastSkipAt = now;
    try {
      button.click();
    } catch (error) {
      log('warn', '広告スキップボタンの操作に失敗しました: ' + String(error));
      return;
    }

    // クリックしただけでは成功扱いにせず、YouTube側で広告表示の終了を確認する。
    if (state.skipVerifyTimer) clearTimeout(state.skipVerifyTimer);
    state.skipVerifyTimer = setTimeout(function () {
      state.skipVerifyTimer = null;
      if (!isAdShowing()) {
        log('info', '広告表示が終了したことを確認しました。');
      } else {
        log('warn', 'スキップ操作後も広告表示が続いています。スキップ成功とは判定していません。');
      }
    }, 1800);
  }

  function normalText(value) {
    return String(value || '').replace(/\s+/g, ' ').trim().toLowerCase();
  }

  function findContinuePrompt() {
    const selectors = [
      'yt-confirm-dialog-renderer',
      'tp-yt-paper-dialog',
      'ytd-enforcement-message-view-model'
    ];
    const phrases = [
      '視聴を続けますか',
      '動画を続けますか',
      '視聴を続ける',
      'continue watching',
      'are you still watching'
    ];
    for (const selector of selectors) {
      let dialogs;
      try { dialogs = document.querySelectorAll(selector); } catch (_) { continue; }
      for (const dialog of dialogs) {
        if (!isVisible(dialog)) continue;
        const text = normalText(dialog.innerText || dialog.textContent);
        if (phrases.some(function (phrase) { return text.includes(normalText(phrase)); })) return dialog;
      }
    }
    return null;
  }

  function tryContinueWatching() {
    if (!state.settings.autoContinue) return;
    const dialog = findContinuePrompt();
    if (!dialog) return;

    const selectors = [
      '#confirm-button',
      'button[aria-label="はい"]',
      'button[aria-label="Yes"]',
      'tp-yt-paper-button#confirm-button',
      'yt-button-shape#confirm-button'
    ];
    for (const selector of selectors) {
      let button;
      try { button = dialog.querySelector(selector); } catch (_) { button = null; }
      if (!isVisible(button)) continue;
      try {
        button.click();
        log('info', 'YouTubeの視聴継続確認を承認しました。');
      } catch (error) {
        log('warn', '視聴継続確認の操作に失敗しました: ' + String(error));
      }
      return;
    }
  }

  function currentVideoKey() {
    try {
      const url = new URL(location.href);
      const id = url.searchParams.get('v');
      if (id) return 'watch:' + id;
      const parts = url.pathname.split('/').filter(Boolean);
      if (parts[0] === 'shorts' && parts[1]) return 'shorts:' + parts[1];
      return url.pathname;
    } catch (_) {
      return location.href;
    }
  }

  function clearStopTimer() {
    if (state.stopTimer) clearTimeout(state.stopTimer);
    state.stopTimer = null;
    state.lastTickAt = 0;
  }

  function resetPlaybackClock() {
    clearStopTimer();
    state.playedSeconds = 0;
    state.stoppedByPlugin = false;
  }

  function scheduleStopTick() {
    if (state.stopTimer || !state.video || state.video.paused || state.video.ended) return;
    if (!(Number(state.settings.autoStopMinutes) > 0)) return;
    state.lastTickAt = Date.now();
    state.stopTimer = setTimeout(stopTick, 1000);
  }

  function stopTick() {
    state.stopTimer = null;
    const video = state.video;
    if (!video || video.paused || video.ended) return;

    const now = Date.now();
    if (state.lastTickAt && !isAdShowing()) {
      state.playedSeconds += Math.max(0, Math.min(2.5, (now - state.lastTickAt) / 1000));
    }
    state.lastTickAt = now;

    const limit = Math.max(0, Number(state.settings.autoStopMinutes) || 0) * 60;
    if (limit > 0 && state.playedSeconds >= limit) {
      state.stoppedByPlugin = true;
      try {
        video.pause();
        log('info', '設定した再生時間に達したため、動画を自動停止しました。');
      } catch (error) {
        log('warn', '動画の自動停止に失敗しました: ' + String(error));
      }
      clearStopTimer();
      return;
    }
    state.stopTimer = setTimeout(stopTick, 1000);
  }

  function bindVideo() {
    const key = currentVideoKey();
    const found = document.querySelector('video.html5-main-video') ||
      document.querySelector('#movie_player video') || document.querySelector('video');

    if (key !== state.videoKey) {
      state.videoKey = key;
      resetPlaybackClock();
    }

    if (found === state.video) {
      if (found && !found.paused) scheduleStopTick();
      return;
    }

    if (state.video) {
      state.video.removeEventListener('play', onVideoPlay);
      state.video.removeEventListener('playing', onVideoPlay);
      state.video.removeEventListener('pause', onVideoPause);
      state.video.removeEventListener('ended', onVideoEnded);
      state.video.removeEventListener('emptied', onVideoEnded);
    }
    clearStopTimer();
    state.video = found;
    if (!found) return;

    found.addEventListener('play', onVideoPlay);
    found.addEventListener('playing', onVideoPlay);
    found.addEventListener('pause', onVideoPause);
    found.addEventListener('ended', onVideoEnded);
    found.addEventListener('emptied', onVideoEnded);
    if (!found.paused) scheduleStopTick();
  }

  function onVideoPlay() {
    if (state.stoppedByPlugin) resetPlaybackClock();
    scheduleStopTick();
  }

  function onVideoPause() {
    clearStopTimer();
  }

  function onVideoEnded() {
    resetPlaybackClock();
  }

  function scheduleActions() {
    if (state.actionTimer) return;
    state.actionTimer = setTimeout(function () {
      state.actionTimer = null;
      bindVideo();
      trySkipAd();
      tryContinueWatching();
    }, 100);
  }

  function observeRoot(root, key) {
    const field = key === 'player' ? 'playerObserver' : 'popupObserver';
    const currentField = key === 'player' ? 'playerRoot' : 'popupRoot';
    if (state[currentField] === root) return;
    if (state[field]) state[field].disconnect();
    state[currentField] = root;
    if (!root) return;
    state[field] = new MutationObserver(scheduleActions);
    state[field].observe(root, {
      childList: true,
      subtree: true,
      attributes: true,
      attributeFilter: ['class', 'disabled', 'aria-disabled', 'hidden']
    });
  }

  function refreshObservers() {
    observeRoot(playerElement(), 'player');
    observeRoot(document.querySelector('ytd-popup-container'), 'popup');
    scheduleActions();
  }

  function cleanup() {
    if (state.bodyObserver) state.bodyObserver.disconnect();
    if (state.playerObserver) state.playerObserver.disconnect();
    if (state.popupObserver) state.popupObserver.disconnect();
    clearStopTimer();
    if (state.actionTimer) clearTimeout(state.actionTimer);
    if (state.skipVerifyTimer) clearTimeout(state.skipVerifyTimer);
    state.listeners.splice(0).forEach(function (remove) {
      try { remove(); } catch (_) {}
    });
    if (state.video) {
      state.video.removeEventListener('play', onVideoPlay);
      state.video.removeEventListener('playing', onVideoPlay);
      state.video.removeEventListener('pause', onVideoPause);
      state.video.removeEventListener('ended', onVideoEnded);
      state.video.removeEventListener('emptied', onVideoEnded);
    }
    try { delete window[INSTANCE_KEY]; } catch (_) {}
  }

  async function start() {
    try {
      const values = await mint.settings.get();
      if (values && typeof values === 'object') {
        state.settings.skipAds = values.skipAds !== false;
        state.settings.autoContinue = values.autoContinue !== false;
        state.settings.autoStopMinutes = Math.max(0, Number(values.autoStopMinutes) || 0);
      }
    } catch (error) {
      log('warn', '設定の読み込みに失敗しました: ' + String(error));
    }

    mint.settings.onChanged(function (values) {
      if (!values) return;
      state.settings.skipAds = values.skipAds !== false;
      state.settings.autoContinue = values.autoContinue !== false;
      state.settings.autoStopMinutes = Math.max(0, Number(values.autoStopMinutes) || 0);
      if (state.settings.autoStopMinutes <= 0) clearStopTimer();
      else if (state.video && !state.video.paused) scheduleStopTick();
      scheduleActions();
    });

    if (document.body) {
      state.bodyObserver = new MutationObserver(refreshObservers);
      state.bodyObserver.observe(document.body, { childList: true });
    }

    addListener(window, 'yt-navigate-finish', refreshObservers);
    addListener(window, 'yt-page-data-updated', refreshObservers);
    addListener(window, 'popstate', refreshObservers);
    addListener(document, 'visibilitychange', scheduleActions);

    refreshObservers();
    log('info', 'プラグインを起動しました。');
    mint.plugin.onUnload(cleanup);
  }

  start().catch(function (error) {
    log('warn', '起動処理に失敗しました: ' + String(error));
    cleanup();
  });
})();