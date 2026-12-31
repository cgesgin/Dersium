// "Güvenlik": password, two-factor authentication and open sessions.
import { call, initAccountPage, load, pageError, scrollToSection } from '../lib/account.js';
import { createPager } from '../lib/pager.js';
import { confirmAction, clearErrors, el, formatAgo, formatDate, formatDay, setBusy, showAlert, showFieldErrors, showOnly, showProblem, NETWORK_ERROR, GENERIC_ERROR } from '../lib/ui.js';

const byId = (id) => document.getElementById(id);

/** Sends one form action and shows its errors in the form. Resolves to the result, or null on failure. */
async function send(form, button, busyText, path, body) {
  if (button.disabled) return null;
  clearErrors(form);
  setBusy(button, true, busyText);
  try {
    const result = await call(path, { method: 'POST', body });
    if (result.ok) return result;
    if (result.data?.code === 'invalid_code') showFieldErrors(form, { code: result.data.detail });
    else showProblem(form, result);
  } catch {
    showAlert(form, NETWORK_ERROR);
  } finally {
    setBusy(button, false);
  }
  return null;
}

// ---------------------------------------------------------------- password

const passwordForm = byId('password-form');
passwordForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  byId('password-saved').hidden = true;
  const result = await send(passwordForm, passwordForm.querySelector('[type=submit]'), 'Kaydediliyor…', '/api/account/password', {
    currentPassword: byId('current-password').value,
    password: byId('new-password').value,
    passwordConfirm: byId('new-password-confirm').value,
  });
  if (!result) return;
  passwordForm.reset();
  byId('password-saved').hidden = false;
  await loadSessions();
});

// ---------------------------------------------------------------- two-factor

const startForm = byId('two-factor-start');
const confirmForm = byId('two-factor-confirm');
const manageForm = byId('two-factor-manage');

/** Shows one step (off, setup, codes, on) and leaves no password, key or code behind in the hidden ones. */
function showStep(step) {
  [startForm, confirmForm, manageForm].forEach((form) => {
    clearErrors(form);
    form.reset();
  });
  if (step !== 'setup') {
    byId('two-factor-qr').replaceChildren();
    byId('two-factor-key').textContent = '';
  }
  if (step !== 'codes') byId('recovery-codes').replaceChildren();
  showOnly('[data-two-factor]', 'data-two-factor', step);
}

async function loadTwoFactor() {
  const state = await load('/api/account/two-factor');
  if (!state) return;
  byId('two-factor-state').textContent = state.enabled ? 'Açık' : 'Kapalı';
  byId('two-factor-since').textContent = state.enabledAtUtc ? `${formatDay(state.enabledAtUtc)} tarihinde açıldı` : 'Google Authenticator gibi bir uygulama gerekir';
  byId('recovery-left').textContent = `Telefonunuza erişemezseniz kullanabileceğiniz tek kullanımlık kodlar · ${state.recoveryCodesLeft} kod kaldı`;
  byId('two-factor-disable').hidden = state.required;
  byId('two-factor-mandatory').hidden = !state.required;
  showStep(state.enabled ? 'on' : 'off');
}

/** Draws the rows of '0'/'1' modules; always dark on white, because scanners need the contrast. */
function drawQr(rows) {
  const ns = 'http://www.w3.org/2000/svg';
  const svg = document.createElementNS(ns, 'svg');
  svg.setAttribute('viewBox', `0 0 ${rows.length} ${rows.length}`);
  svg.setAttribute('role', 'img');
  svg.setAttribute('aria-label', 'Doğrulama uygulaması için QR kod');
  svg.setAttribute('shape-rendering', 'crispEdges');
  const path = document.createElementNS(ns, 'path');
  path.setAttribute('d', rows.flatMap((row, y) => [...row].map((dark, x) => (dark === '1' ? `M${x} ${y}h1v1h-1z` : ''))).join(''));
  svg.append(path);
  byId('two-factor-qr').replaceChildren(svg);
}

function showRecoveryCodes(codes) {
  showStep('codes');
  byId('recovery-codes').replaceChildren(...codes.map((code) => el('li', null, code)));
  byId('two-factor-title').focus();
}

startForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  const result = await send(startForm, startForm.querySelector('[type=submit]'), 'Hazırlanıyor…', '/api/account/two-factor/setup',
    { password: byId('two-factor-password').value });
  if (!result) return;
  showStep('setup');
  drawQr(result.data.qr);
  byId('two-factor-key').textContent = result.data.secret.match(/.{1,4}/g).join(' ');
  byId('two-factor-code').focus();
});

confirmForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  const result = await send(confirmForm, confirmForm.querySelector('[type=submit]'), 'Doğrulanıyor…', '/api/account/two-factor/confirm',
    { code: byId('two-factor-code').value });
  if (!result) return;
  byId('two-factor-state').textContent = 'Açık';
  showRecoveryCodes(result.data.recoveryCodes);
  await loadSessions(); // the other sessions were ended
});

byId('two-factor-cancel').addEventListener('click', () => showStep('off'));
byId('recovery-done').addEventListener('click', loadTwoFactor);

manageForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  const result = await send(manageForm, manageForm.querySelector('[type=submit]'), 'Üretiliyor…', '/api/account/two-factor/recovery-codes',
    { code: byId('two-factor-manage-code').value });
  if (result) showRecoveryCodes(result.data.recoveryCodes);
});

byId('two-factor-disable').addEventListener('click', async (event) => {
  const button = event.currentTarget;
  if (!(await confirmAction({ title: 'İki aşamalı doğrulama kapatılsın mı?', text: 'Hesabınız yalnızca şifrenizle korunur.', action: 'Doğrulamayı kapat', danger: true }))) return;
  const result = await send(manageForm, button, 'Kapatılıyor…', '/api/account/two-factor/disable',
    { code: byId('two-factor-manage-code').value });
  if (result) await loadTwoFactor();
});

// ---------------------------------------------------------------- sessions

async function endSession(button, path, method) {
  const alert = byId('sessions-alert');
  alert.hidden = true;
  setBusy(button, true, 'Kapatılıyor…');
  try {
    const result = await call(path, { method });
    if (!result.ok) {
      alert.textContent = result.data?.detail || GENERIC_ERROR;
      alert.hidden = false;
    }
    await loadSessions();
  } catch {
    pageError();
  }
  setBusy(button, false);
}

function renderSession(session) {
  const item = el('li', 'ds-row ds-row--wrap');
  const device = session.device || 'Bilinmeyen cihaz';
  const main = el('span', 'ds-row-main');
  const lastSeen = session.isCurrent ? 'Şu an etkin' : `Son kullanım: ${formatAgo(session.lastSeenAtUtc)}`;
  main.append(el('span', 'ds-row-title', device), el('span', 'ds-row-sub', `${lastSeen} · Giriş: ${formatDate(session.createdAtUtc)}`));
  item.append(main);
  if (session.isCurrent) {
    item.append(el('span', 'ds-status', 'Bu cihaz'));
  } else {
    const end = el('button', 'ds-btn ds-btn--sm ds-btn-ghost', 'Oturumu kapat');
    end.type = 'button';
    end.setAttribute('aria-label', `Oturumu kapat: ${device}`);
    end.addEventListener('click', () => endSession(end, `/api/account/sessions/${session.id}`, 'DELETE'));
    item.append(end);
  }
  return item;
}

const showSessions = createPager(byId('session-list'), byId('session-pager'), 'oturumdan');

async function loadSessions() {
  const sessions = await load('/api/account/sessions');
  if (!sessions) return;
  showSessions(sessions.map(renderSession));
  byId('end-others').hidden = sessions.length < 2;
}

byId('end-others').addEventListener('click', async (event) => {
  const button = event.currentTarget;
  if (await confirmAction({ title: 'Diğer oturumlar kapatılsın mı?', text: 'Bu cihaz dışındaki tüm cihazlarda yeniden giriş yapmanız gerekir.', action: 'Oturumları kapat' })) endSession(button, '/api/account/sessions/end-others', 'POST');
});

const [profile] = await Promise.all([initAccountPage(), loadTwoFactor(), loadSessions()]);
if (profile) byId('password-user').value = profile.userName;
scrollToSection();
