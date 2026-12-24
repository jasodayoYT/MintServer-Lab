mint.action.onClicked(async function () {
  var selected = String(window.getSelection() || '');
  var text = (selected || (document.body ? document.body.innerText : '')).replace(/\s+/g, '');
  var saved = await mint.storage.local.get('speed');
  var speed = saved.speed || 500;
  var minutes = Math.max(1, Math.round(text.length / speed));
  await mint.ui.showToast({ message: (selected ? '選択中: ' : 'ページ全体: ') + text.length + ' 文字 / 約 ' + minutes + ' 分', duration: 3500 });
});
