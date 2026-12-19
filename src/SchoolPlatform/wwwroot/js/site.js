// Public website navigation: current-page marking and the full-screen mobile menu (< 900px).
// The menu is a modal dialog: the rest of the page is made inert, the page does not scroll
// behind it, Escape and "Kapat" close it and focus returns to the "Menü" button.

const DESKTOP = window.matchMedia('(min-width: 901px)');

function markCurrentPage() {
  const path = window.location.pathname.replace(/\/+$/, '') || '/';
  document.querySelectorAll('a[data-nav-link]').forEach((link) => {
    const target = new URL(link.href, window.location.origin).pathname.replace(/\/+$/, '') || '/';
    if (target === path) link.setAttribute('aria-current', 'page');
  });
}

function setupMenu() {
  const menu = document.getElementById('site-menu');
  const openButton = document.querySelector('[data-menu-open]');
  if (!menu || !openButton) return;

  const background = () => Array.from(document.body.children).filter((node) => node !== menu && node.tagName !== 'SCRIPT');

  const close = (returnFocus = true) => {
    if (menu.hidden) return;
    menu.hidden = true;
    document.documentElement.classList.remove('ds-scroll-locked');
    background().forEach((node) => { node.inert = false; });
    openButton.setAttribute('aria-expanded', 'false');
    if (returnFocus) openButton.focus();
  };

  const open = () => {
    menu.hidden = false;
    document.documentElement.classList.add('ds-scroll-locked');
    background().forEach((node) => { node.inert = true; });
    openButton.setAttribute('aria-expanded', 'true');
    menu.querySelector('[data-menu-close]')?.focus();
  };

  openButton.addEventListener('click', open);
  menu.querySelector('[data-menu-close]')?.addEventListener('click', () => close());
  menu.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') {
      event.preventDefault();
      close();
    }
  });
  // A link to a section of the current page (/#nasil on /) does not load a new page.
  menu.querySelectorAll('a').forEach((link) => link.addEventListener('click', () => close(false)));
  DESKTOP.addEventListener('change', (event) => { if (event.matches) close(false); });
}

markCurrentPage();
setupMenu();
