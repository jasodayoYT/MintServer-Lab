(function () {
  'use strict';

  var STYLE_ID = 'mint-web-customizer-style';
  var settings = {
    onlyDomains: '',
    darkMode: false,
    fontSize: 100,
    lineHeight: 1.5,
    hideCookieBanners: false,
    normalizeHeaders: false,
    customCss: ''
  };

  function domainMatches() {
    var raw = String(settings.onlyDomains || '').trim();
    if (!raw) return true;
    var host = location.hostname.toLowerCase();
    var candidates = raw.split(/[,\n;]/).map(function (value) {
      return value.trim().toLowerCase().replace(/^https?:\/\//, '').replace(/\/.*$/, '');
    }).filter(Boolean);
    return candidates.some(function (domain) {
      return host === domain || host.endsWith('.' + domain);
    });
  }

  function safeCustomCss(value) {
    return String(value || '')
      .slice(0, 2000)
      .replace(/@import[\s\S]*?;?/gi, '')
      .replace(/url\s*\([^)]*\)/gi, 'none')
      .replace(/expression\s*\(/gi, '')
      .replace(/javascript\s*:/gi, '')
      .replace(/behavior\s*:/gi, '');
  }

  function buildCss() {
    if (!domainMatches()) return '';

    var css = [];
    var font = Math.max(75, Math.min(150, Number(settings.fontSize) || 100));
    var line = Math.max(1, Math.min(2.5, Number(settings.lineHeight) || 1.5));

    if (font !== 100) {
      css.push('html{font-size:' + font + '% !important;}');
    }
    if (line !== 1.5) {
      css.push('body,body *{line-height:' + line + ' !important;}');
    }
    if (settings.darkMode) {
      css.push('html{color-scheme:dark !important;background:#171717 !important;}');
      css.push('body{background-color:#171717 !important;color:#e8e8e8 !important;}');
      css.push('input,textarea,select,button{color-scheme:dark !important;}');
    }
    if (settings.hideCookieBanners) {
      css.push('[role="dialog"][id*="cookie" i],[role="dialog"][class*="cookie" i],[id*="cookie-banner" i],[class*="cookie-banner" i],[id*="consent-banner" i],[class*="consent-banner" i]{display:none !important;visibility:hidden !important;}');
    }
    if (settings.normalizeHeaders) {
      css.push('header[style*="position:fixed"],header[style*="position: fixed"],header[style*="position:sticky"],header[style*="position: sticky"],[role="banner"][style*="position:fixed"],[role="banner"][style*="position: fixed"]{position:static !important;top:auto !important;}');
    }

    var extra = safeCustomCss(settings.customCss);
    if (extra) css.push(extra);
    return css.join('\n');
  }

  function apply() {
    var style = document.getElementById(STYLE_ID);
    var css = buildCss();
    if (!css) {
      if (style) style.remove();
      return;
    }
    if (!style) {
      style = document.createElement('style');
      style.id = STYLE_ID;
      (document.head || document.documentElement).appendChild(style);
    }
    if (style.textContent !== css) style.textContent = css;
  }

  function readSettings(values) {
    if (!values) return;
    settings.onlyDomains = String(values.onlyDomains || '');
    settings.darkMode = values.darkMode === true;
    settings.fontSize = Number(values.fontSize) || 100;
    settings.lineHeight = Number(values.lineHeight) || 1.5;
    settings.hideCookieBanners = values.hideCookieBanners === true;
    settings.normalizeHeaders = values.normalizeHeaders === true;
    settings.customCss = String(values.customCss || '').slice(0, 2000);
    apply();
  }

  mint.settings.onChanged(readSettings);
  mint.plugin.onLoad(async function () {
    try {
      readSettings(await mint.settings.get());
      mint.debug.log('WebCustomizerを起動しました。');
    } catch (error) {
      mint.debug.warn('設定の読み込みに失敗しました: ' + String(error));
    }
  });
  mint.plugin.onUnload(function () {
    var style = document.getElementById(STYLE_ID);
    if (style) style.remove();
  });
})();
