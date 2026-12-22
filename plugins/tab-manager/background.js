(function () {
  'use strict';

  var reportedDuplicates = {};
  var overThreshold = false;
  var scanTimer = null;
  var settings = { notifyDuplicates: true, tabWarningThreshold: 20 };

  function notify(title, message, id) {
    return mint.notifications.show({
      id: id,
      title: title,
      message: message,
      type: 'info',
      duration: 7000
    }).catch(function (error) {
      mint.debug.warn('通知に失敗しました: ' + String(error));
    });
  }

  function normalizeUrl(raw) {
    try {
      var url = new URL(raw);
      if (url.protocol !== 'http:' && url.protocol !== 'https:') return '';
      url.hash = '';
      return url.href;
    } catch (_) {
      return '';
    }
  }

  function hashText(value) {
    var hash = 2166136261;
    for (var i = 0; i < value.length; i++) {
      hash ^= value.charCodeAt(i);
      hash = Math.imul(hash, 16777619);
    }
    return (hash >>> 0).toString(16);
  }

  async function scanTabs() {
    var tabs;
    try {
      tabs = await mint.tabs.query({});
    } catch (error) {
      mint.debug.warn('タブ一覧を取得できません: ' + String(error));
      return;
    }

    var groups = {};
    tabs.forEach(function (tab) {
      var key = normalizeUrl(tab.url);
      if (!key) return;
      if (!groups[key]) groups[key] = [];
      groups[key].push(tab);
    });

    var currentDuplicates = {};
    if (settings.notifyDuplicates) {
      Object.keys(groups).forEach(function (url) {
        var group = groups[url];
        if (group.length < 2) return;
        var key = hashText(url);
        currentDuplicates[key] = true;
        if (reportedDuplicates[key]) return;
        var title = group[0].title || '同じページ';
        notify('重複タブを検出しました', title + ' など同じURLのタブが ' + group.length + ' 個開いています。', 'tab-duplicate-' + key);
      });
    }
    reportedDuplicates = currentDuplicates;

    var threshold = Math.max(0, Number(settings.tabWarningThreshold) || 0);
    if (threshold > 0 && tabs.length >= threshold) {
      if (!overThreshold) {
        notify('タブが増えています', '現在 ' + tabs.length + ' 個のタブが開いています。不要なタブを整理できます。', 'tab-count-warning');
      }
      overThreshold = true;
    } else {
      overThreshold = false;
    }
  }

  function requestScan() {
    if (scanTimer) clearTimeout(scanTimer);
    scanTimer = setTimeout(function () {
      scanTimer = null;
      scanTabs();
    }, 450);
  }

  mint.events.onTabCreated(requestScan);
  mint.events.onTabUpdated(requestScan);
  mint.events.onTabRemoved(requestScan);

  mint.settings.onChanged(function (values) {
    if (!values) return;
    settings.notifyDuplicates = values.notifyDuplicates !== false;
    settings.tabWarningThreshold = Math.max(0, Number(values.tabWarningThreshold) || 0);
    requestScan();
  });

  mint.settings.onButton(function (event) {
    if (event && event.key === 'scanNow') {
      scanTabs();
      notify('スキャン完了', '現在開いているタブを確認しました。', 'tab-scan-complete');
    }
  });

  mint.plugin.onLoad(async function () {
    try {
      var values = await mint.settings.get();
      if (values) {
        settings.notifyDuplicates = values.notifyDuplicates !== false;
        settings.tabWarningThreshold = Math.max(0, Number(values.tabWarningThreshold) || 0);
      }
      await scanTabs();
      mint.debug.log('TabManagerを起動しました。');
    } catch (error) {
      mint.debug.warn('起動時スキャンに失敗しました: ' + String(error));
    }
  });

  mint.plugin.onUnload(function () {
    if (scanTimer) clearTimeout(scanTimer);
    scanTimer = null;
  });
})();
