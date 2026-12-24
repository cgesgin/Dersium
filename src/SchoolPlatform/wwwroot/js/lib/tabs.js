// Tabs of the account portal: one panel at a time, arrow keys, and the open tab in the address (#panel-id).

const tabs = () => [...document.querySelectorAll('[role=tab]')];

function select(tab) {
  tabs().forEach((other) => {
    const selected = other === tab;
    other.setAttribute('aria-selected', String(selected));
    other.tabIndex = selected ? 0 : -1;
    // An attribute, not `hidden`: the overview shows every panel on wide screens (see .ds-tabpanel--phone).
    document.getElementById(other.getAttribute('aria-controls')).toggleAttribute('data-off', !selected);
  });
}

function open(tab) {
  select(tab);
  tab.focus();
  tab.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  history.replaceState(null, '', `#${tab.getAttribute('aria-controls')}`);
}

function selectFromAddress() {
  const target = window.location.hash.slice(1);
  const tab = tabs().find((t) => !t.hidden && t.getAttribute('aria-controls') === target);
  if (tab) select(tab);
}

/** Sets a tab's text and whether it is offered; an open tab that disappears gives way to the first one. */
export function updateTab(panelId, { label, visible = true }) {
  const tab = document.getElementById(`tab-${panelId}`);
  if (!tab) return;
  if (label) tab.textContent = label;
  if (tab.hidden === !visible) return;
  tab.hidden = !visible;
  if (visible) selectFromAddress();
  else if (tab.getAttribute('aria-selected') === 'true') select(tabs()[0]);
}

export function wireTabs() {
  tabs().forEach((tab) => {
    tab.addEventListener('click', () => open(tab));
    tab.addEventListener('keydown', (event) => {
      const offered = tabs().filter((t) => !t.hidden);
      const index = offered.indexOf(tab);
      const next = { ArrowRight: index + 1, ArrowLeft: index - 1 + offered.length, Home: 0, End: offered.length - 1 }[event.key];
      if (next === undefined) return;
      event.preventDefault();
      open(offered[next % offered.length]);
    });
  });
  window.addEventListener('hashchange', selectFromAddress);
  selectFromAddress();
}
