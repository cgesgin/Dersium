// Four-step school application (Register → Address → Contact → Review) + Done.
// Every step is validated by the server before moving on; the final submission is validated again.
// The draft (non-secret application data only) is kept in sessionStorage so a refresh or the
// browser's back button does not lose it; it is removed after a successful submission.
import { apiRequest } from '../lib/api.js';
import { clearErrors, showFieldErrors, showAlert, showProblem, setBusy, NETWORK_ERROR } from '../lib/ui.js';

const DRAFT_KEY = 'dersium.application.draft';
const STEP_NAMES = { 1: 'Okul', 2: 'Adres', 3: 'Yetkili', 4: 'Onay' };
const STEP_TITLES = { 1: 'Okul bilgileri', 2: 'Adres bilgileri', 3: 'Yetkili kişi', 4: 'Bilgilerinizi kontrol edin', 5: 'Başvurunuz alındı' };
const FIELD_STEP = {
  schoolName: 1, level: 1, kurumKodu: 1,
  il: 2, ilce: 2, address: 2,
  contactFullName: 3, contactTitle: 3, contactEmail: 3, contactPhone: 3,
  kvkkAccepted: 4,
};
const FIELDS = Object.keys(FIELD_STEP).filter((f) => f !== 'kvkkAccepted');

const ilSelect = document.getElementById('il');
const ilceSelect = document.getElementById('ilce');
let provinces = [];
let current = 1;
let draft = loadDraft();

function loadDraft() {
  try {
    const value = JSON.parse(sessionStorage.getItem(DRAFT_KEY) || 'null');
    if (value && typeof value === 'object') return value;
  } catch {
    // ignore a damaged draft
  }
  return { values: {}, maxStep: 1, submissionKey: crypto.randomUUID() };
}

function saveDraft() {
  try {
    sessionStorage.setItem(DRAFT_KEY, JSON.stringify(draft));
  } catch {
    // storage may be unavailable (private mode); the form still works in memory
  }
}

function readStep(step) {
  for (const name of FIELDS.filter((f) => FIELD_STEP[f] === step)) {
    const input = document.getElementsByName(name)[0];
    draft.values[name] = input.value;
  }
  saveDraft();
}

function fillInputs() {
  for (const name of FIELDS) {
    const input = document.getElementsByName(name)[0];
    if (name === 'ilce') continue;
    if (draft.values[name] !== undefined) input.value = draft.values[name];
  }
  fillDistricts(draft.values.ilce);
}

function fillDistricts(selected) {
  const province = provinces.find((p) => p.ad === ilSelect.value);
  ilceSelect.replaceChildren();
  if (!province) {
    ilceSelect.append(new Option('Önce il seçin', ''));
    ilceSelect.disabled = true;
    return;
  }
  ilceSelect.append(new Option('Seçiniz', ''));
  province.ilceler.forEach((name) => ilceSelect.append(new Option(name, name)));
  ilceSelect.disabled = false;
  if (selected && province.ilceler.includes(selected)) ilceSelect.value = selected;
}

function formData() {
  return {
    ...Object.fromEntries(FIELDS.map((f) => [f, draft.values[f] ?? ''])),
    kvkkAccepted: document.getElementById('kvkkAccepted').checked,
    submissionKey: draft.submissionKey,
  };
}

function renderIndicator(step) {
  document.querySelectorAll('[data-step-label]').forEach((item) => {
    const n = Number(item.dataset.stepLabel);
    item.dataset.state = n < step ? 'done' : n === step ? 'current' : 'pending';
    if (n === step) item.setAttribute('aria-current', 'step');
    else item.removeAttribute('aria-current');
  });
  document.querySelectorAll('[data-bar]').forEach((bar) => {
    const number = Number(bar.dataset.bar);
    bar.dataset.on = number < step ? 'done' : number === step ? 'current' : '';
  });
  document.getElementById('step-mobile-text').textContent = `Adım ${step} / 4 · ${STEP_NAMES[step]}`;
}

const LEVEL_LABELS = { 'okul-oncesi': 'Okul öncesi', ilkokul: 'İlkokul', ortaokul: 'Ortaokul', lise: 'Lise', 'birden-fazla': 'Birden fazla kademe' };

// Same display format the server stores (ApplicationValidator.NormalizePhone); unchanged when not recognisable.
function formatPhone(phone) {
  let d = (phone || '').replace(/\D/g, '');
  if (d.length === 12 && d.startsWith('90')) d = '0' + d.slice(2);
  else if (d.length === 10 && d[0] !== '0') d = '0' + d;
  if (d.length !== 11 || d[0] !== '0' || d[1] === '0') return phone || '';
  return `${d.slice(0, 4)} ${d.slice(4, 7)} ${d.slice(7, 9)} ${d.slice(9)}`;
}

function renderReview() {
  const v = draft.values;
  const values = {
    schoolName: v.schoolName, level: LEVEL_LABELS[v.level] || '', kurumKodu: v.kurumKodu,
    place: [v.il, v.ilce].filter(Boolean).join(' / '), address: v.address,
    contactFullName: v.contactFullName, contactTitle: v.contactTitle, contactEmail: v.contactEmail, contactPhone: formatPhone(v.contactPhone),
  };
  document.querySelectorAll('[data-review]').forEach((dd) => { dd.textContent = (values[dd.dataset.review] || '').trim(); });
}

function show(step, { push = true, focus = true } = {}) {
  current = step;
  const done = step === 5;
  document.getElementById('steps-content').hidden = done;
  document.querySelectorAll('section[data-step]').forEach((s) => { s.hidden = Number(s.dataset.step) !== step; });
  document.querySelector('[data-step="5"]').hidden = !done;
  document.querySelectorAll('[data-panel]').forEach((p) => { p.hidden = Number(p.dataset.panel) !== step; });
  if (!done) renderIndicator(step);
  if (step === 4) renderReview();
  document.title = `${STEP_TITLES[step]} — Dersium`;
  if (push) history.pushState({ step }, '', `#adim-${step}`);
  if (focus) document.getElementById(`h-step${step}`)?.focus();
}

// Browser back/forward moves between the steps (never past the furthest validated step).
window.addEventListener('popstate', (event) => {
  if (current === 5) return;
  const step = Math.min(event.state?.step || 1, draft.maxStep);
  show(step, { push: false });
});

async function validateStep(step, form) {
  const result = await apiRequest('/api/applications/validate', { method: 'POST', body: { step, form: formData() } });
  if (result.ok) return true;
  if (result.status === 429) {
    showAlert(form, 'Çok fazla deneme yapıldı. Lütfen birkaç dakika sonra tekrar deneyin.');
    return false;
  }
  routeErrors(result, form);
  return false;
}

// Server errors may concern an earlier step (e.g. the institution code was taken meanwhile).
function routeErrors(result, form) {
  const errors = result.data?.errors;
  if (errors) {
    const steps = Object.keys(errors).map((k) => FIELD_STEP[k]).filter(Boolean);
    const target = steps.length ? Math.min(...steps) : current;
    if (target !== current) show(target, { focus: false });
    const targetForm = document.querySelector(`[data-step-form="${target}"]`);
    clearErrors(targetForm);
    showFieldErrors(targetForm, errors);
    return;
  }
  showProblem(form, result);
}

function clientErrors(step) {
  const v = draft.values;
  const errors = {};
  const req = (name, message) => { if (!(v[name] || '').trim()) errors[name] = message; };
  if (step === 1) {
    req('schoolName', 'Okulun resmi adını girin.');
    req('level', 'Kademe seçin.');
    if (!(v.kurumKodu || '').trim()) errors.kurumKodu = 'Kurum kodunu girin.';
    else if (!/^\d{6}$/.test(v.kurumKodu.trim())) errors.kurumKodu = 'Kurum kodu 6 haneli bir sayı olmalıdır.';
  } else if (step === 2) {
    req('il', 'İl seçin.');
    if (v.il) req('ilce', 'İlçe seçin.');
    req('address', 'Açık adresi girin.');
  } else if (step === 3) {
    req('contactFullName', 'Ad soyad girin.');
    req('contactTitle', 'Unvan girin.');
    if (!(v.contactEmail || '').trim()) errors.contactEmail = 'E-posta adresini girin.';
    else if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v.contactEmail.trim())) errors.contactEmail = 'Geçerli bir e-posta adresi girin.';
    req('contactPhone', 'Telefon numarasını girin.');
  }
  return errors;
}

document.querySelectorAll('[data-step-form]').forEach((form) => {
  const step = Number(form.dataset.stepForm);
  const submit = form.querySelector('button[type="submit"]');

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    if (submit.disabled) return;
    clearErrors(form);

    if (step < 4) {
      readStep(step);
      if (showFieldErrors(form, clientErrors(step))) return;
      setBusy(submit, true, 'Kontrol ediliyor…');
      try {
        if (await validateStep(step, form)) {
          draft.maxStep = Math.max(draft.maxStep, step + 1);
          saveDraft();
          // After "Düzenle" from the review, continue straight back to the review.
          show(draft.maxStep >= 4 ? 4 : step + 1);
        }
      } catch {
        showAlert(form, NETWORK_ERROR);
      } finally {
        setBusy(submit, false);
      }
      return;
    }

    // Step 4: submit the application.
    if (!document.getElementById('kvkkAccepted').checked) {
      showFieldErrors(form, { kvkkAccepted: 'Devam etmek için KVKK Aydınlatma Metni’ni okuduğunuzu işaretleyin.' });
      return;
    }
    setBusy(submit, true, 'Gönderiliyor…');
    form.querySelectorAll('button').forEach((b) => { b.disabled = true; });
    try {
      const result = await apiRequest('/api/applications', { method: 'POST', body: formData() });
      if (result.ok) {
        sessionStorage.removeItem(DRAFT_KEY);
        renderDone(result.data);
        history.replaceState({ step: 5 }, '', '#basvuru-alindi');
        show(5, { push: false });
        return;
      }
      if (result.status === 429) showAlert(form, 'Çok fazla deneme yapıldı. Lütfen birkaç dakika sonra tekrar deneyin.');
      else routeErrors(result, form);
    } catch {
      // Safe to retry: the submission key makes a repeated submit return the same application.
      showAlert(form, NETWORK_ERROR);
    } finally {
      setBusy(submit, false);
      form.querySelectorAll('button').forEach((b) => { b.disabled = false; });
    }
  });

  form.querySelector('[data-back]')?.addEventListener('click', () => {
    if (step < 4) readStep(step);
    show(step - 1);
  });
});

document.querySelectorAll('[data-edit]').forEach((button) => {
  button.addEventListener('click', () => show(Number(button.dataset.edit)));
});

ilSelect.addEventListener('change', () => fillDistricts(null));

function renderDone(application) {
  document.getElementById('application-number').textContent = application.number;
  // Timeline derived from the real status of the stored application.
  const status = application.status;
  const states = {
    received: ['done', 'current', 'pending', 'pending'],
    under_review: ['done', 'current', 'pending', 'pending'],
    approved: ['done', 'done', 'current', 'pending'],
    active: ['done', 'done', 'done', 'done'],
    rejected: ['done', 'done', 'pending', 'pending'],
  }[status] || ['done', 'current', 'pending', 'pending'];
  const labels = { done: 'Tamamlandı', current: 'Devam ediyor', pending: 'Bekliyor' };
  ['received', 'review', 'open', 'setup'].forEach((key, i) => {
    const row = document.querySelector(`[data-timeline="${key}"]`);
    row.dataset.state = states[i];
    row.querySelector('.ds-status-value').textContent = labels[states[i]];
  });
}

async function init() {
  try {
    const result = await apiRequest('/api/applications/locations');
    if (result.ok) {
      provinces = result.data;
      provinces.forEach((p) => ilSelect.append(new Option(p.ad, p.ad)));
    }
  } catch {
    // Address step shows a network error when continuing.
  }
  fillInputs();
  const requested = Number((window.location.hash.match(/^#adim-(\d)$/) || [])[1]) || 1;
  const step = Math.min(Math.max(requested, 1), draft.maxStep, 4);
  history.replaceState({ step }, '', `#adim-${step}`);
  show(step, { push: false, focus: false });
  document.querySelector(`[data-step-form="${step}"] .ds-input, [data-step-form="${step}"] .ds-select`)?.focus();
}

init();
