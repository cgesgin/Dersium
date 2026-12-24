// "Başvurularım": the signed-in user's own school applications.
import { initAccountPage, load } from '../lib/account.js';
import { el, formatDate } from '../lib/ui.js';

const STATUS = { received: 'Alındı', under_review: 'İnceleniyor', approved: 'Onaylandı', rejected: 'Onaylanmadı', active: 'Okul açıldı' };

function render(application) {
  const item = el('li', 'ds-row ds-row--wrap');
  const main = el('span', 'ds-row-main');
  main.append(
    el('span', 'ds-row-title', application.schoolName),
    el('span', 'ds-row-sub', `${application.number} · ${application.ilce} / ${application.il}`),
    el('span', 'ds-row-sub', `Başvuru: ${formatDate(application.submittedAtUtc)} · Son güncelleme: ${formatDate(application.statusChangedAtUtc)}`),
  );
  if (application.note) main.append(el('span', 'ds-row-sub', `Açıklama: ${application.note}`));
  item.append(main, el('span', 'ds-status', STATUS[application.status] || application.status));
  return item;
}

const [profile, applications] = await Promise.all([initAccountPage(), load('/api/account/applications')]);
if (applications) {
  document.getElementById('application-list').replaceChildren(...applications.map(render));
  document.getElementById('applications-section').hidden = applications.length === 0;
  document.getElementById('applications-empty').hidden = applications.length > 0;
}
if (profile) document.getElementById('unverified-note').hidden = profile.emailVerified;
