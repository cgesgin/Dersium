// Runs synchronously in <head>, before the stylesheet paints, so the page never flashes in the
// wrong theme. Loaded as a classic (non-module) script: CSP forbids inline scripts.
// Order: the user's saved choice → the operating system's preference → dark (default).
(function () {
  var theme = null;
  try {
    var saved = window.localStorage.getItem('dersium-theme');
    if (saved === 'light' || saved === 'dark') theme = saved;
  } catch (e) {
    // Storage may be blocked (privacy settings); fall back to the system preference.
  }
  if (!theme) {
    theme = window.matchMedia && window.matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
  }
  document.documentElement.setAttribute('data-theme', theme);
})();
