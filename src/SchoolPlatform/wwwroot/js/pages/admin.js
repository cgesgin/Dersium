// Platform administration: review school applications (requires the platform role + 2FA session).
import { apiRequest } from '../lib/api.js';
import { clearErrors, showAlert, showProblem, setBusy, el, wireLogout, formatDate, NETWORK_ERROR, GENERIC_ERROR } from '../lib/ui.js';

const STATUS = { received: 'Yeni', under_review: 'İnceleniyor', approved: 'Onaylandı (kurulum bekliyor)', rejected: 'Reddedildi', active: 'Aktif' };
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
  else if (result.status === 403 && result.data?.code === 'platform_admin_required') window.location.assign('/select-school');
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
    for (const a of result.data) {
      const row = el('tr');
      row.append(el('td', null, a.number), el('td', null, a.schoolName), el('td', null, a.kurumKodu),
        el('td', null, `${a.il} / ${a.ilce}`), el('td', null, STATUS[a.status] || a.status), el('td', null, formatDate(a.submittedAtUtc)));
      const cell = el('td');
      const open = el('button', 'ds-btn ds-btn--sm ds-btn-ghost', 'İncele');
      open.type = 'button';
      open.setAttribute('aria-label', `${a.number} numaralı başvuruyu incele`);
      open.addEventListener('click', () => openDetail(a.id));
      cell.append(open);
      row.append(cell);
      body.append(row);
    }
  } catch {
    alert.textContent = NETWORK_ERROR;
    alert.hidden = false;
  }
}

function renderDetail(a) {
  current = a;
  document.getElementById('detail-title').textContent = `${a.number} · ${a.schoolName}`;
  const fields = [
    ['Durum', STATUS[a.status] || a.status], ['Okul adı', a.schoolName], ['Kademe', a.level], ['Kurum kodu', a.kurumKodu],
    ['İl / İlçe', `${a.il} / ${a.ilce}`], ['Açık adres', a.address], ['Yetkili kişi', a.contactFullName], ['Unvan', a.contactTitle],
    ['E-posta', a.contactEmail], ['Telefon', a.contactPhone], ['Başvuru tarihi', formatDate(a.submittedAtUtc)],
  ];
  if (a.decisionNote) fields.push(['Karar açıklaması', a.decisionNote]);
  const dl = document.getElementById('detail-fields');
  dl.replaceChildren();
  for (const [label, value] of fields) {
    const row = el('div', 'ds-review-row');
    row.append(el('dt', null, label), el('dd', null, value));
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
    if (action === 'reject' && !window.confirm('Başvuru reddedilsin mi? Yetkili kişiye e-posta gönderilir.')) return;
    if (action === 'approve' && !window.confirm('Başvuru onaylansın ve okul açılsın mı?')) return;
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
        form.hidden = false;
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
  document.getElementById('detail').hidden = true;
  current = null;
});

document.querySelectorAll('[data-filter]').forEach((tab) => {
  tab.addEventListener('click', () => {
    filter = tab.dataset.filter;
    document.querySelectorAll('[data-filter]').forEach((t) => t.setAttribute('aria-pressed', String(t === tab)));
    loadList();
  });
});

loadList();
