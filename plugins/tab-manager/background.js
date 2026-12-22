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

  async function scanTabs(manual) {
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
    var newDuplicateGroups = 0;
    var duplicateTabs = 0;
    if (settings.notifyDuplicates) {
      Object.keys(groups).forEach(function (url) {
        var group = groups[url];
        if (group.length < 2) return;
        var key = hashText(url);
        currentDuplicates[key] = true;
        duplicateTabs += group.length;
        if (!reportedDuplicates[key]) newDuplicateGroups++;
      });
    }
    reportedDuplicates = currentDuplicates;

    var threshold = Math.max(0, Number(settings.tabWarningThreshold) || 0);
    var thresholdReached = threshold > 0 && tabs.length >= threshold;
    var messages = [];

    if (newDuplicateGroups > 0) {
      messages.push('新しい重複URLを ' + newDuplicateGroups + ' 組検出しました（該当タブ合計 ' + duplicateTabs + ' 個）。');
    }
    if (thresholdReached && !overThreshold) {
      messages.push('タブが ' + tabs.length + ' 個開いています。不要なタブを整理できます。');
    }
    if (manual) {
      messages.push('スキャン完了: ' + tabs.length + ' 個のタブを確認しました。');
    }
    overThreshold = thresholdReached;

    if (messages.length > 0) {
      await notify('TabManager', messages.join(' '), 'tab-manager-summary');
    }
  }

  function requestScan() {
    if (scanTimer) clearTimeout(scanTimer);
    scanTimer = setTimeout(function () {
      scanTimer = null;
      scanTabs(false).catch(function (error) {
        mint.debug.warn('タブスキャンに失敗しました: ' + String(error));
      });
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
      scanTabs(true).catch(function (error) {
        mint.debug.warn('手動スキャンに失敗しました: ' + String(error));
      });
    }
  });

  mint.plugin.onLoad(async function () {
    try {
      var values = await mint.settings.get();
      if (values) {
        settings.notifyDuplicates = values.notifyDuplicates !== false;
        settings.tabWarningThreshold = Math.max(0, Number(values.tabWarningThreshold) || 0);
      }
      await scanTabs(false);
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
