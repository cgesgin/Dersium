// Overview and "Okullarım": own schools, pending invitations and (overview) the latest application.
import { safeLocalPath } from '../lib/api.js';
import { call, clearPageError, initAccountPage, load, pageError } from '../lib/account.js';
import { applicationRow, isOngoing, row, stageOf, stepState } from '../lib/account-rows.js';
import { createPager } from '../lib/pager.js';
import { updateTab } from '../lib/tabs.js';
import { formatDate, el, setBusy } from '../lib/ui.js';

const isOverview = document.getElementById('applications-card') !== null;
const OVERVIEW_SCHOOLS = 5; // the rest is behind "Tümü"
const schoolList = document.getElementById('school-list');
const showSchools = isOverview
  ? (rows) => schoolList.replaceChildren(...rows.slice(0, OVERVIEW_SCHOOLS))
  : createPager(schoolList, document.getElementById('school-pager'), 'okuldan');

const show = (id, visible) => {
  const node = document.getElementById(id);
  if (node) node.hidden = !visible;
};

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
    `${invitation.roleName} olarak davet edildiniz · ${invitation.il} · Davet eden: ${invitation.invitedBy} · Son gün: ${formatDate(invitation.expiresAtUtc)}`,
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
  const count = data.invitations.length;
  show('invitations-section', count > 0 || !isOverview);
  show('invitations-empty', count === 0 && data.emailVerified);
  updateTab('davetler', { label: count ? `Davetler (${count})` : 'Davetler', visible: count > 0 || !isOverview });
  show('unverified-note', !data.emailVerified);
}

function renderSchools(data) {
  const count = data.schools.length;
  const isEmpty = count === 0 && !data.isPlatformAdmin;
  showSchools(data.schools.map((school, index) => row(
    school.initials,
    school.name,
    [school.roles.join(', '), school.il].filter(Boolean).join(' · '),
    [button('Panele git', index === 0 ? 'ds-btn-primary' : 'ds-btn-secondary', `Panele git: ${school.name}`,
      (node) => act(node, 'Açılıyor…', '/api/schools/select', { okulId: school.id }))],
  )));
  show('schools-section', count > 0);
  show('empty-state', count === 0 && (isEmpty || !isOverview));
  if (isOverview) {
    updateTab('okullar', { label: isEmpty ? 'Başlarken' : 'Okullarım' });
    if (isEmpty) document.getElementById('page-lead').textContent = 'Hesabınız hazır. Bir okula katıldığınızda her şey burada olacak.';
  } else {
    updateTab('okullar', { label: count ? `Okullar (${count})` : 'Okullar' });
    updateTab('platform', { visible: data.isPlatformAdmin });
  }
  show('platform-block', data.isPlatformAdmin);
}

/** The newest unfinished application, or else the newest one, with its progress. */
function renderLatestApplication(applications) {
  const latest = applications.find(isOngoing) || applications[0];
  show('application-empty', !latest);
  show('application-details', Boolean(latest));
  const stage = latest && stageOf(latest);
  show('application-progress', Boolean(stage));
  if (!latest) return;
  document.getElementById('application-latest').replaceChildren(applicationRow(latest));
  if (!stage) return;
  const progress = document.getElementById('application-progress');
  progress.querySelectorAll('.ds-mobile-bars span').forEach((bar, index) => { bar.dataset.on = stepState(stage, index + 1); });
  progress.querySelector('.ds-hint').textContent = `Adım ${stage.step} / 4 · ${stage.text}`;
}

async function refresh() {
  const [invitations, memberships, applications] = await Promise.all([
    load('/api/account/invitations'),
    load('/api/schools/memberships'),
    isOverview ? load('/api/account/applications') : null,
  ]);
  if (applications) renderLatestApplication(applications);
  if (invitations) renderInvitations(invitations);
  if (memberships) renderSchools(memberships);
}

const [profile] = await Promise.all([initAccountPage(), refresh()]);
if (isOverview && profile) document.getElementById('page-title').textContent = `Hoş geldiniz, ${profile.givenName || profile.displayName}`;
