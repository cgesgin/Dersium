// Client-side paging for the short lists of the account portal.
import { el } from './ui.js';

const PAGE_SIZE = 5;

/**
 * Returns a function that shows `nodes` in `list`, a page at a time, and draws the controls in `nav`.
 * `noun` is the counted thing in the ablative ("oturumdan"). The open page is kept when the list is reloaded.
 */
export function createPager(list, nav, noun) {
  let page = 0;

  function control(text, target, { disabled = false, current = false } = {}, nodes) {
    const button = el('button', 'ds-pager-btn', text);
    button.type = 'button';
    button.disabled = disabled;
    if (current) button.setAttribute('aria-current', 'page');
    button.addEventListener('click', () => {
      page = target;
      show(nodes);
      nav.querySelector('[aria-current]').focus(); // the clicked button was replaced
    });
    return button;
  }

  function show(nodes) {
    const pages = Math.max(1, Math.ceil(nodes.length / PAGE_SIZE));
    page = Math.min(page, pages - 1);
    const start = page * PAGE_SIZE;
    const visible = nodes.slice(start, start + PAGE_SIZE);
    list.replaceChildren(...visible);
    nav.hidden = pages === 1;
    const buttons = el('span', 'ds-pager-buttons');
    buttons.append(
      control('Önceki', page - 1, { disabled: page === 0 }, nodes),
      ...Array.from({ length: pages }, (_, i) => control(String(i + 1), i, { current: i === page }, nodes)),
      control('Sonraki', page + 1, { disabled: page === pages - 1 }, nodes),
    );
    nav.replaceChildren(el('span', 'ds-hint', `${nodes.length} ${noun} ${start + 1}–${start + visible.length} arası`), buttons);
  }

  return show;
}
