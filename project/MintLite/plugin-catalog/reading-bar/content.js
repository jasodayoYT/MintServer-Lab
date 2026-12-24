(function () {
  var bar = document.createElement('div');
  bar.id = 'mint-reading-bar';
  document.documentElement.appendChild(bar);
  function update() {
    var h = document.documentElement.scrollHeight - window.innerHeight;
    bar.style.width = (h > 0 ? window.scrollY / h * 100 : 0) + '%';
  }
  window.addEventListener('scroll', update, { passive: true });
  update();
  mint.plugin.onUnload(function () { window.removeEventListener('scroll', update); bar.remove(); });
})();
