// Runs synchronously in <head> before the app boots, so the page never flashes the
// wrong theme. Must stay in sync with ThemeService (same storage key and values).
(function () {
  var theme = 'light';
  try {
    var stored = localStorage.getItem('notbook.theme');
    if (stored === 'light' || stored === 'dark') {
      theme = stored;
    } else if (window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches) {
      theme = 'dark';
    }
  } catch (e) {
    // Storage blocked: fall back to light.
  }
  document.documentElement.setAttribute('data-theme', theme);
})();
