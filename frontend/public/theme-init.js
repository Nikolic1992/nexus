// Runs before the bundle so a dark-theme user never sees a light flash. Keep in step with src/lib/theme.ts.
(function () {
  var preference = null;
  try {
    preference = localStorage.getItem('nexus.theme');
  } catch {
    // Storage can be blocked; follow the system theme.
  }
  var dark =
    preference === 'dark' || (preference !== 'light' && matchMedia('(prefers-color-scheme: dark)').matches);
  document.documentElement.classList.toggle('dark', dark);
})();
