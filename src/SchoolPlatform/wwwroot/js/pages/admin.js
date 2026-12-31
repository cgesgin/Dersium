// Platform administration: review school applications (requires the platform role + 2FA session).
import { apiRequest } from '../lib/api.js';
import { load, showName } from '../lib/account.js';
import { cell, clearErrors, confirmAction, statusLabel, showAlert, showProblem, setBusy, el, wireLogout, formatDate, NETWORK_ERROR, GENERIC_ERROR } from '../lib/ui.js';

const STATUS = { received: 'Yeni', under_review: 'İnceleniyor', approved: 'Onaylandı (kurulum bekliyor)', rejected: 'Reddedildi', active: 'Aktif' };
const TONE = { received: 'wait', under_review: 'wait', approved: 'wait', rejected: 'off', active: 'ok' };
const statusOf = (status) => statusLabel(STATUS[status] || status, TONE[status]);
const ACTIONS = {
  received: ['review', 'approve', 'reject'],
  under_review: ['approve', 'reject'],
  approved: ['provision'],
  rejected: [],
  active: [],
};
const DONE = {
  review: 'Başvuru incelemeye alındı.',
  approve: 'Başvuru onaylandı ve okul açıldı.',
  reject: 'Başvuru reddedildi.',
  provision: 'Kurulum tamamlandı ve okul açıldı.',
};

let filter = 'received';
let current = null;
const form = document.getElementById('decision-form');

wireLogout();

async function call(path, options) {
  const result = await apiRequest(path, options);
  if (result.status === 401) window.location.assign('/login?expired=1');
  else if (result.status === 403 && result.data?.code === 'platform_admin_required') window.location.assign('/hesap');
  return result;
}

async function loadList() {
  const alert = document.getElementById('list-alert');
  alert.hidden = true;
  const body = document.getElementById('applications-body');
  try {
    const result = await call(`/api/admin/applications${filter ? `?status=${filter}` : ''}`);
    if (!result.ok) {
      alert.textContent = result.data?.detail || GENERIC_ERROR;
      alert.hidden = false;
      return;
    }
    body.replaceChildren();
    document.getElementById('list-empty').hidden = result.data.length > 0;
    body.closest('.ds-table-wrap').hidden = result.data.length === 0;
    for (const a of result.data) {
      const row = el('tr');
      row.setAttribute('role', 'row');
      row.dataset.application = a.id;
      row.append(cell('Başvuru no', a.number), cell('Okul', a.schoolName, true), cell('Kurum kodu', a.kurumKodu),
        cell('İl / İlçe', `${a.il} / ${a.ilce}`), cell('Durum', statusOf(a.status)), cell('Tarih', formatDate(a.submittedAtUtc)));
      const actions = cell(null);
      actions.dataset.actions = '';
      const open = el('button', 'ds-btn ds-btn--sm ds-btn-ghost', 'İncele');
      open.type = 'button';
      open.setAttribute('aria-label', `${a.number} numaralı başvuruyu incele`);
      open.addEventListener('click', () => openDetail(a.id));
      actions.append(open);
      row.append(actions);
      body.append(row);
    }
    markOpen();
  } catch {
    alert.textContent = NETWORK_ERROR;
    alert.hidden = false;
  }
}

/** The list shows which application is open next to it. */
function markOpen() {
  document.querySelectorAll('#applications-body tr').forEach((row) => row.toggleAttribute('data-selected', row.dataset.application === String(current?.id)));
}

function renderDetail(a) {
  current = a;
  markOpen();
  document.getElementById('detail-title').textContent = a.schoolName;
  const fields = [
    ['Durum', statusOf(a.status)], ['Başvuru no', a.number], ['Okul adı', a.schoolName], ['Kademe', a.level], ['Kurum kodu', a.kurumKodu],
    ['İl / İlçe', `${a.il} / ${a.ilce}`], ['Açık adres', a.address], ['Yetkili kişi', a.contactFullName], ['Unvan', a.contactTitle],
    ['E-posta', a.contactEmail], ['Telefon', a.contactPhone], ['Başvuru tarihi', formatDate(a.submittedAtUtc)],
  ];
  if (a.decisionNote) fields.push(['Karar açıklaması', a.decisionNote]);
  const dl = document.getElementById('detail-fields');
  dl.replaceChildren();
  for (const [label, value] of fields) {
    const row = el('div', label === 'Açık adres' || label === 'Karar açıklaması' ? 'ds-facts-wide' : null);
    const dd = el('dd');
    dd.append(value ?? '');
    row.append(el('dt', null, label), dd);
    dl.append(row);
  }
  const history = document.getElementById('detail-history');
  history.replaceChildren();
  for (const h of a.history) {
    const item = el('li');
    item.dataset.state = 'done';
    const label = el('span', 'ds-status-label');
    const dot = el('span', 'ds-dot');
    dot.setAttribute('aria-hidden', 'true');
    label.append(dot, `${STATUS[h.toStatus] || h.toStatus}${h.changedBy ? ` · ${h.changedBy}` : ''}${h.note ? ` — ${h.note}` : ''}`);
    item.append(label, el('span', 'ds-status-value', formatDate(h.changedAtUtc)));
    history.append(item);
  }
  const allowed = ACTIONS[a.status] || [];
  form.querySelectorAll('[data-action]').forEach((b) => { b.hidden = !allowed.includes(b.dataset.action); });
  document.getElementById('note-field').hidden = !allowed.some((x) => x === 'approve' || x === 'reject');
  form.hidden = allowed.length === 0;
}

async function openDetail(id) {
  clearErrors(form);
  document.getElementById('decision-success').hidden = true;
  document.getElementById('decision-note').value = '';
  const result = await call(`/api/admin/applications/${id}`);
  if (!result.ok) {
    const alert = document.getElementById('list-alert');
    alert.textContent = result.data?.detail || GENERIC_ERROR;
    alert.hidden = false;
    return;
  }
  renderDetail(result.data);
  const detail = document.getElementById('detail');
  detail.hidden = false;
  document.getElementById('detail-title').focus();
}

form.querySelectorAll('[data-action]').forEach((button) => {
  button.addEventListener('click', async () => {
    if (!current || button.disabled) return;
    const action = button.dataset.action;
    if (action === 'reject' && !(await confirmAction({ title: 'Başvuru reddedilsin mi?', text: `${current.schoolName} için yetkili kişiye e-posta gönderilir.`, action: 'Başvuruyu reddet', danger: true }))) return;
    if (action === 'approve' && !(await confirmAction({ title: 'Başvuru onaylansın mı?', text: `${current.schoolName} açılır ve yetkili kişi için hesap oluşturulur.`, action: 'Onayla ve okulu aç' }))) return;
    clearErrors(form);
    const success = document.getElementById('decision-success');
    success.hidden = true;
    setBusy(button, true, 'İşleniyor…');
    form.querySelectorAll('[data-action]').forEach((b) => { b.disabled = true; });
    try {
      const note = document.getElementById('decision-note').value.trim() || null;
      const body = action === 'approve' || action === 'reject' ? { note } : undefined;
      const result = await call(`/api/admin/applications/${current.id}/${action}`, { method: 'POST', body });
      if (result.ok) {
        renderDetail(result.data.application);
        let message = DONE[action];
        if (result.data.notificationSent === false) message += ' Ancak bilgilendirme e-postası gönderilemedi; yetkili kişiye ayrıca ulaşın.';
        success.textContent = message;
        success.hidden = false;
        document.getElementById('detail-title').focus();
        await loadList();
      } else {
        if (result.status === 409) await openDetail(current.id); // show the current state first
        showProblem(form, result);
      }
    } catch {
      showAlert(form, NETWORK_ERROR);
    } finally {
      setBusy(button, false);
      form.querySelectorAll('[data-action]').forEach((b) => { b.disabled = false; });
    }
  });
});

document.getElementById('detail-close').addEventListener('click', () => {
  const opened = document.querySelector('#applications-body tr[data-selected] button');
  document.getElementById('detail').hidden = true;
  current = null;
  markOpen();
  opened?.focus();
});

document.querySelectorAll('[data-filter]').forEach((tab) => {
  tab.addEventListener('click', () => {
    filter = tab.dataset.filter;
    document.querySelectorAll('[data-filter]').forEach((t) => t.setAttribute('aria-pressed', String(t === tab)));
    loadList();
  });
});

load('/api/account/profile').then((profile) => { if (profile) showName(profile); });
loadList();
