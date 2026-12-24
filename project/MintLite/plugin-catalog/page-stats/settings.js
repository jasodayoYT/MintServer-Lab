(async function () {
  var input = document.getElementById('speed');
  var status = document.getElementById('status');
  var saved = await mint.storage.local.get('speed');
  input.value = saved.speed || 500;
  status.textContent = '';
  document.getElementById('save').addEventListener('click', async function () {
    var n = Math.max(100, Math.min(2000, parseInt(input.value, 10) || 500));
    input.value = n;
    await mint.storage.local.set({ speed: n });
    status.textContent = '保存しました';
  });
  document.documentElement.setAttribute('data-ready', '1');
})();
