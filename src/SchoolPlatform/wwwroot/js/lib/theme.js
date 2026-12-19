// Theme control shared by every page. The initial theme is already set by /js/theme-init.js.
// Every element with [data-theme-toggle] becomes a toggle: its label names the theme it switches TO
// ("Açık tema" while dark, "Koyu tema" while light), as in the design.

const STORAGE_KEY = 'dersium-theme';
const root = document.documentElement;

function readSaved() {
  try {
    const value = window.localStorage.getItem(STORAGE_KEY);
    return value === 'light' || value === 'dark' ? value : null;
  } catch {
    return null;
  }
}

export function currentTheme() {
  return root.getAttribute('data-theme') === 'light' ? 'light' : 'dark';
}

function updateToggles() {
  const isLight = currentTheme() === 'light';
  for (const button of document.querySelectorAll('[data-theme-toggle]')) {
    button.textContent = isLight ? 'Koyu tema' : 'Açık tema';
    button.setAttribute('aria-pressed', isLight ? 'true' : 'false');
    button.setAttribute('aria-label', isLight ? 'Koyu temaya geç' : 'Açık temaya geç');
  }
}

function apply(theme) {
  root.setAttribute('data-theme', theme);
  updateToggles();
}

/** Switches theme and remembers the user's choice (it then overrides the system preference). */
export function setTheme(theme) {
  apply(theme);
  try {
    window.localStorage.setItem(STORAGE_KEY, theme);
  } catch {
    // Not persisted when storage is blocked; the choice still applies to this page.
  }
}

export function initTheme() {
  updateToggles();
  document.addEventListener('click', (event) => {
    const button = event.target instanceof Element ? event.target.closest('[data-theme-toggle]') : null;
    if (button) setTheme(currentTheme() === 'light' ? 'dark' : 'light');
  });

  // Follow the operating system only while the user has not chosen a theme.
  const media = window.matchMedia ? window.matchMedia('(prefers-color-scheme: light)') : null;
  media?.addEventListener?.('change', (event) => {
    if (!readSaved()) apply(event.matches ? 'light' : 'dark');
  });

  // Keep other open tabs in step.
  window.addEventListener('storage', (event) => {
    if (event.key === STORAGE_KEY && (event.newValue === 'light' || event.newValue === 'dark')) apply(event.newValue);
  });
}

initTheme();
