(function () {
  'use strict';

  var ALARM_NAME = 'focus-timer-session';
  var current = null;
  var settings = { focusMinutes: 25, breakMinutes: 5, autoStartBreak: true };
  var finishing = false;

  function reportError(action, error) {
    mint.debug.warn(action + 'に失敗しました: ' + String(error));
  }

  function readSettings(values) {
    if (!values) return;
    settings.focusMinutes = Math.max(1, Math.min(180, Number(values.focusMinutes) || 25));
    settings.breakMinutes = Math.max(1, Math.min(60, Number(values.breakMinutes) || 5));
    settings.autoStartBreak = values.autoStartBreak !== false;
  }

  async function saveState() {
    if (current) await mint.storage.local.set({ session: current });
    else await mint.storage.local.remove('session');
  }

  async function stopTimer(message) {
    await mint.alarms.clear(ALARM_NAME);
    current = null;
    await saveState();
    if (message) {
      await mint.notifications.show({
        title: 'FocusTimer',
        message: message,
        type: 'info',
        duration: 6000
      });
    }
  }

  async function startPhase(phase, minutes) {
    var duration = Math.max(1, Number(minutes) || 1);
    await mint.alarms.clear(ALARM_NAME);
    current = {
      phase: phase,
      startedAt: Date.now(),
      endsAt: Date.now() + duration * 60000,
      durationMinutes: duration
    };
    await saveState();
    await mint.alarms.create(ALARM_NAME, { delayInMinutes: duration });
    await mint.notifications.show({
      title: phase === 'focus' ? '集中タイム開始' : '休憩タイム開始',
      message: phase === 'focus' ? duration + '分間の集中を始めましょう。' : duration + '分間休憩しましょう。',
      type: 'info',
      duration: 6000
    });
  }

  async function finishPhase() {
    if (finishing || !current) return;
    finishing = true;
    try {
      var finished = current.phase;
      await mint.alarms.clear(ALARM_NAME);
      current = null;
      await saveState();

      if (finished === 'focus') {
        await mint.notifications.show({
          title: '集中タイム終了',
          message: 'お疲れさまでした。集中時間が終了しました。',
          type: 'info',
          duration: 7000
        });
        if (settings.autoStartBreak) {
          await startPhase('break', settings.breakMinutes);
        }
      } else {
        await mint.notifications.show({
          title: '休憩タイム終了',
          message: '休憩が終了しました。次の集中タイムを始められます。',
          type: 'info',
          duration: 7000
        });
      }
    } finally {
      finishing = false;
    }
  }

  async function restoreSession() {
    var data = await mint.storage.local.get('session');
    var saved = data && data.session;
    if (!saved || (saved.phase !== 'focus' && saved.phase !== 'break') || !Number(saved.endsAt)) {
      current = null;
      return;
    }

    var remaining = saved.endsAt - Date.now();
    if (remaining <= 0) {
      current = saved;
      await finishPhase();
      return;
    }

    current = saved;
    await mint.alarms.clear(ALARM_NAME);
    await mint.alarms.create(ALARM_NAME, {
      delayInMinutes: Math.max(0.5, remaining / 60000)
    });
  }

  mint.settings.onChanged(readSettings);

  mint.settings.onButton(function (event) {
    if (!event) return;
    var action = null;
    if (event.key === 'startFocus') {
      action = startPhase('focus', settings.focusMinutes);
    } else if (event.key === 'startBreak') {
      action = startPhase('break', settings.breakMinutes);
    } else if (event.key === 'stopTimer') {
      action = stopTimer('タイマーを停止しました。');
    }
    if (action) action.catch(function (error) { reportError('タイマー操作', error); });
  });

  mint.alarms.onAlarm(function (event) {
    if (event && event.name === ALARM_NAME) {
      finishPhase().catch(function (error) { reportError('タイマー終了処理', error); });
    }
  });

  mint.plugin.onLoad(async function () {
    try {
      readSettings(await mint.settings.get());
      await restoreSession();
      mint.debug.log('FocusTimerを起動しました。');
    } catch (error) {
      reportError('起動処理', error);
    }
  });
})();
