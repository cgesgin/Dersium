import { apiRequest, safeLocalPath } from '../lib/api.js';
import { el, wireLogout, NETWORK_ERROR, GENERIC_ERROR } from '../lib/ui.js';

const list = document.getElementById('school-list');
const loading = document.getElementById('loading');
const alertBox = document.getElementById('page-alert');
const platformBlock = document.getElementById('platform-block');

wireLogout();

function showError(message) {
  alertBox.textContent = message;
  alertBox.hidden = false;
}

async function select(button, school) {
  if (button.getAttribute('aria-disabled') === 'true') return;
  list.querySelectorAll('button').forEach((b) => b.setAttribute('aria-disabled', 'true'));
  button.setAttribute('aria-busy', 'true');
  button.querySelector('.ds-card-action').textContent = 'Açılıyor…';
  alertBox.hidden = true;
  try {
    const result = await apiRequest('/api/schools/select', { method: 'POST', body: { okulId: school.id } });
    if (result.ok) {
      window.location.assign(safeLocalPath(result.data?.redirectUrl, '/dashboard'));
      return;
    }
    if (result.status === 401) {
      window.location.assign('/login?expired=1');
      return;
    }
    showError(result.data?.detail || GENERIC_ERROR);
    await load(); // the list may have changed (e.g. a membership was removed)
  } catch {
    showError(NETWORK_ERROR);
  }
  list.querySelectorAll('button').forEach((b) => b.removeAttribute('aria-disabled'));
  button.removeAttribute('aria-busy');
  button.querySelector('.ds-card-action').textContent = 'Seç';
}

function render(data) {
  document.getElementById('user-name').textContent = data.displayName;
  list.replaceChildren();
  for (const school of data.schools) {
    const button = el('button', 'ds-card');
    button.type = 'button';
    const initials = el('span', 'ds-initials', school.initials);
    initials.setAttribute('aria-hidden', 'true');
    const text = el('span');
    text.append(el('span', 'ds-card-name', school.name),
      el('span', 'ds-card-sub', [school.roles.join(', '), school.il].filter(Boolean).join(' · ')));
    const action = el('span', 'ds-card-action', 'Seç');
    action.setAttribute('aria-hidden', 'true');
    button.append(initials, text, action);
    button.setAttribute('aria-label', `${school.name} okulunu seç`);
    button.addEventListener('click', () => select(button, school));
    const item = el('li');
    item.append(button);
    list.append(item);
  }
  platformBlock.hidden = !data.isPlatformAdmin;
}

async function load() {
  try {
    const result = await apiRequest('/api/schools/memberships');
    loading.hidden = true;
    if (result.status === 401) {
      window.location.assign('/login?expired=1');
      return;
    }
    if (!result.ok) {
      showError(result.data?.detail || GENERIC_ERROR);
      return;
    }
    // Nothing to choose: users without memberships get the dedicated screen.
    if (result.data.schools.length === 0 && !result.data.isPlatformAdmin) {
      window.location.replace('/no-school');
      return;
    }
    render(result.data);
  } catch {
    loading.hidden = true;
    showError(NETWORK_ERROR);
  }
}

load();
