(function () {
  'use strict';

  var HOST_ID = 'mint-translate-assistant-host';
  var settings = { targetLanguage: 'ja', showTranslateButton: true };
  var host = null;
  var button = null;
  var selectedText = '';
  var updateTimer = null;

  function ensureButton() {
    if (host && host.isConnected) return;
    host = document.createElement('div');
    host.id = HOST_ID;
    host.style.position = 'fixed';
    host.style.zIndex = '2147483647';
    host.style.display = 'none';
    host.style.pointerEvents = 'auto';

    var shadow = host.attachShadow({ mode: 'closed' });
    var style = document.createElement('style');
    style.textContent = ':host{all:initial}button{font:600 13px system-ui,sans-serif;color:#fff;background:#1a73e8;border:0;border-radius:18px;padding:8px 14px;box-shadow:0 3px 12px rgba(0,0,0,.25);cursor:pointer;white-space:nowrap}button:hover{background:#1558b0}button:focus{outline:2px solid #fff;outline-offset:2px}';
    button = document.createElement('button');
    button.type = 'button';
    button.textContent = '翻訳';
    button.setAttribute('aria-label', '選択した文章をGoogle翻訳で開く');
    button.addEventListener('mousedown', function (event) { event.preventDefault(); });
    button.addEventListener('click', translateSelection);
    shadow.appendChild(style);
    shadow.appendChild(button);
    (document.body || document.documentElement).appendChild(host);
  }

  function hideButton() {
    if (host) host.style.display = 'none';
    selectedText = '';
  }

  function updateButton() {
    updateTimer = null;
    if (!settings.showTranslateButton) {
      hideButton();
      return;
    }

    var selection = window.getSelection();
    var text = selection ? selection.toString().trim() : '';
    if (!text || text.length < 2 || !selection.rangeCount) {
      hideButton();
      return;
    }

    var range = selection.getRangeAt(0);
    var rect = range.getBoundingClientRect();
    if (!rect || (!rect.width && !rect.height)) {
      hideButton();
      return;
    }

    selectedText = text;
    ensureButton();

    var left = Math.min(Math.max(8, rect.left), Math.max(8, window.innerWidth - 92));
    var top = rect.bottom + 8;
    if (top + 42 > window.innerHeight) top = Math.max(8, rect.top - 48);
    host.style.left = Math.round(left) + 'px';
    host.style.top = Math.round(top) + 'px';
    host.style.display = 'block';
  }

  function scheduleUpdate() {
    if (updateTimer) clearTimeout(updateTimer);
    updateTimer = setTimeout(updateButton, 180);
  }

  async function translateSelection() {
    var text = selectedText;
    if (!text) return;
    if (text.length > 3000) {
      mint.debug.warn('選択文字数が多すぎます。3000文字以内で選択してください。');
      hideButton();
      return;
    }

    var language = String(settings.targetLanguage || 'ja');
    var url = 'https://translate.google.com/?sl=auto&tl=' +
      encodeURIComponent(language) + '&text=' + encodeURIComponent(text) + '&op=translate';
    try {
      await mint.tabs.create({ url: url, active: true });
      hideButton();
    } catch (error) {
      mint.debug.warn('Google翻訳を開けませんでした: ' + String(error));
    }
  }

  function readSettings(values) {
    if (!values) return;
    settings.targetLanguage = String(values.targetLanguage || 'ja');
    settings.showTranslateButton = values.showTranslateButton !== false;
    if (!settings.showTranslateButton) hideButton();
    else scheduleUpdate();
  }

  document.addEventListener('mouseup', scheduleUpdate, true);
  document.addEventListener('keyup', scheduleUpdate, true);
  document.addEventListener('selectionchange', scheduleUpdate, true);
  window.addEventListener('scroll', hideButton, true);
  window.addEventListener('resize', hideButton, true);

  mint.settings.onChanged(readSettings);
  mint.plugin.onLoad(async function () {
    try {
      readSettings(await mint.settings.get());
      mint.debug.log('TranslateAssistantを起動しました。');
    } catch (error) {
      mint.debug.warn('設定の読み込みに失敗しました: ' + String(error));
    }
  });

  mint.plugin.onUnload(function () {
    if (updateTimer) clearTimeout(updateTimer);
    document.removeEventListener('mouseup', scheduleUpdate, true);
    document.removeEventListener('keyup', scheduleUpdate, true);
    document.removeEventListener('selectionchange', scheduleUpdate, true);
    window.removeEventListener('scroll', hideButton, true);
    window.removeEventListener('resize', hideButton, true);
    if (host) host.remove();
    host = null;
    button = null;
    selectedText = '';
  });
})();
