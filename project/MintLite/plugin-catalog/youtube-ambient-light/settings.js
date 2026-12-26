(function () {
  'use strict';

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
  var keys = ['enabled', 'intensity', 'spread', 'blur', 'saturation', 'hideNative', 'smooth'];
  var status = document.getElementById('status');

  function element(id) { return document.getElementById(id); }
  function value(id) { return element(id).type === 'checkbox' ? element(id).checked : Number(element(id).value); }
  function setValue(id, next) {
    if (element(id).type === 'checkbox') element(id).checked = !!next;
    else element(id).value = String(next);
    updateOutput(id);
  }
  function updateOutput(id) {
    var output = element(id + 'Value');
    if (!output) return;
    output.textContent = element(id).value + (id === 'blur' ? 'px' : '%');
  }
  function markPreset(name) {
    document.querySelectorAll('[data-preset]').forEach(function (button) {
      button.classList.toggle('active', button.getAttribute('data-preset') === name);
    });
  }
  function applyPreset(name) {
    var preset = PRESETS[name];
    if (!preset) return;
    Object.keys(preset).forEach(function (key) { setValue(key, preset[key]); });
    markPreset(name);
  }
  function currentSettings() {
    var result = {};
    keys.forEach(function (key) { result[key] = value(key); });
    result.preset = 'custom';
    return result;
  }
  async function save(settings) {
    var entries = Object.keys(settings);
    for (var i = 0; i < entries.length; i++) {
      await mint.settings.set(entries[i], settings[entries[i]]);
    }
    status.textContent = '保存しました';
  }

  async function init() {
    try {
      var saved = await mint.settings.get();
      var config = Object.assign({}, DEFAULTS, saved || {});
      keys.forEach(function (key) { setValue(key, config[key]); });
      markPreset(config.preset || 'natural');
      status.textContent = '';
    } catch (error) {
      keys.forEach(function (key) { setValue(key, DEFAULTS[key]); });
      markPreset('natural');
      status.textContent = '設定を読み込めませんでした';
    }

    keys.forEach(function (key) {
      element(key).addEventListener('input', function () {
        updateOutput(key);
        markPreset('custom');
      });
      element(key).addEventListener('change', function () {
        var config = currentSettings();
        save(config).catch(function () { status.textContent = '保存できませんでした'; });
      });
    });

    document.querySelectorAll('[data-preset]').forEach(function (button) {
      button.addEventListener('click', function () {
        var name = button.getAttribute('data-preset');
        applyPreset(name);
        var config = Object.assign({ enabled: value('enabled'), hideNative: value('hideNative'), smooth: value('smooth'), preset: name }, PRESETS[name]);
        save(config).catch(function () { status.textContent = '保存できませんでした'; });
      });
    });

    element('reset').addEventListener('click', function () {
      keys.forEach(function (key) { setValue(key, DEFAULTS[key]); });
      markPreset('natural');
      save(Object.assign({}, DEFAULTS)).catch(function () { status.textContent = '保存できませんでした'; });
    });
  }

  init();
})();
