// Overview and "Okullarım": own schools and pending invitations.
import { safeLocalPath } from '../lib/api.js';
import { call, clearPageError, initAccountPage, load, pageError } from '../lib/account.js';
import { el, formatDate, setBusy } from '../lib/ui.js';

const show = (id, visible) => {
  const node = document.getElementById(id);
  if (node) node.hidden = !visible;
};

function row(initials, title, sub, actions) {
  const item = el('li', 'ds-row ds-row--wrap');
  const box = el('span', 'ds-initials', initials);
  box.setAttribute('aria-hidden', 'true');
  const main = el('span', 'ds-row-main');
  main.append(el('span', 'ds-row-title', title), el('span', 'ds-row-sub', sub));
  const buttons = el('span', 'ds-row-actions');
  buttons.append(...actions);
  item.append(box, main, buttons);
  return item;
}

function button(text, style, label, onClick) {
  const node = el('button', `ds-btn ds-btn--sm ${style}`, text);
  node.type = 'button';
  node.setAttribute('aria-label', label);
  node.addEventListener('click', () => onClick(node));
  return node;
}

/** Runs one action; opens the returned page, otherwise reloads the lists. */
async function act(node, busyText, path, body) {
  clearPageError();
  setBusy(node, true, busyText);
  try {
    const result = await call(path, { method: 'POST', body });
    if (result.ok && result.data?.redirectUrl) {
      window.location.assign(safeLocalPath(result.data.redirectUrl, '/dashboard'));
      return;
    }
    if (!result.ok) pageError(result);
    await refresh(); // the lists may have changed meanwhile (cancelled invitation, removed membership)
  } catch {
    pageError();
  }
  setBusy(node, false);
}

function renderInvitations(data) {
  document.getElementById('invitation-list').replaceChildren(...data.invitations.map((invitation) => row(
    invitation.schoolInitials,
    invitation.schoolName,
    `${invitation.roleName} · ${invitation.il} · Davet eden: ${invitation.invitedBy} · Son gün: ${formatDate(invitation.expiresAtUtc)}`,
    [
      button('Kabul et', 'ds-btn-primary', `Kabul et: ${invitation.schoolName}`,
        (node) => act(node, 'Kabul ediliyor…', `/api/account/invitations/${invitation.id}/accept`)),
      button('Reddet', 'ds-btn-ghost', `Reddet: ${invitation.schoolName}`, (node) => {
        if (window.confirm(`${invitation.schoolName} okulunun davetini reddetmek istiyor musunuz? Katılmak için yeni bir davet gerekir.`)) {
          act(node, 'Reddediliyor…', `/api/account/invitations/${invitation.id}/decline`);
        }
      }),
    ],
  )));
  show('invitations-section', data.invitations.length > 0);
  show('unverified-note', !data.emailVerified);
}

function renderSchools(data) {
  document.getElementById('school-list').replaceChildren(...data.schools.map((school) => row(
    school.initials,
    school.name,
    [school.roles.join(', '), school.il].filter(Boolean).join(' · '),
    [button('Aç', 'ds-btn-secondary', `${school.name} okulunu seç`,
      (node) => act(node, 'Açılıyor…', '/api/schools/select', { okulId: school.id }))],
  )));
  show('schools-section', data.schools.length > 0);
  show('empty-state', data.schools.length === 0 && !data.isPlatformAdmin);
  show('platform-block', data.isPlatformAdmin);
}

async function refresh() {
  const [invitations, memberships] = await Promise.all([load('/api/account/invitations'), load('/api/schools/memberships')]);
  if (invitations) renderInvitations(invitations);
  if (memberships) renderSchools(memberships);
}

await Promise.all([initAccountPage(), refresh()]);
