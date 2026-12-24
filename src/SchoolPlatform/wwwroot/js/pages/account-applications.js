// "Başvurularım": the signed-in user's own school applications.
import { initAccountPage, load } from '../lib/account.js';
import { applicationRow, isOngoing, stageOf, stepState } from '../lib/account-rows.js';
import { createPager } from '../lib/pager.js';
import { updateTab } from '../lib/tabs.js';
import { el } from '../lib/ui.js';

const STEPS = ['Başvuru alındı', 'İnceleniyor', 'Okulun açılması', 'Kurulum'];
const STATES = { done: 'Tamamlandı', current: 'Devam ediyor', pending: 'Bekliyor' };

const byId = (id) => document.getElementById(id);
const showPast = createPager(byId('past-list'), byId('past-pager'), 'başvurudan');

function ongoingCard(application) {
  const card = el('section', 'ds-section');
  card.setAttribute('aria-label', application.schoolName);
  const rows = el('ul', 'ds-rows');
  rows.append(applicationRow(application));
  const steps = el('ol', 'ds-status-list ds-status-list--compact');
  steps.append(...STEPS.map((name, index) => {
    const item = el('li');
    item.dataset.state = stepState(stageOf(application), index + 1);
    const label = el('span', 'ds-status-label');
    const dot = el('span', 'ds-dot');
    dot.setAttribute('aria-hidden', 'true');
    label.append(dot, name);
    item.append(label, el('span', 'ds-status-value', STATES[item.dataset.state]));
    return item;
  }));
  card.append(rows, steps);
  return card;
}

const [profile, applications] = await Promise.all([initAccountPage(), load('/api/account/applications')]);
if (applications) {
  const ongoing = applications.filter(isOngoing);
  const past = applications.filter((application) => !isOngoing(application));
  byId('application-list').replaceChildren(...ongoing.map(ongoingCard));
  byId('ongoing-empty').hidden = ongoing.length > 0;
  showPast(past.map(applicationRow));
  byId('past-empty').hidden = past.length > 0;
  updateTab('devam-eden', { label: ongoing.length ? `Devam eden (${ongoing.length})` : 'Devam eden' });
}
if (profile) byId('unverified-note').hidden = profile.emailVerified;
