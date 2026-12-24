// "İletişim ve bildirimler": the sign-in address (read-only), phone and security alerts.
import { call, initAccountPage, showName } from '../lib/account.js';
import { clearErrors, setBusy, showAlert, showProblem, NETWORK_ERROR } from '../lib/ui.js';

const phoneForm = document.getElementById('phone-form');
const alertsForm = document.getElementById('alerts-form');
const submits = [phoneForm, alertsForm].map((form) => form.querySelector('[type=submit]'));
let current; // last saved profile: each form sends the other form's saved value along

function fill(profile) {
  current = profile;
  document.getElementById('email').textContent = profile.email || '';
  document.getElementById('email-state').textContent = profile.emailVerified ? 'Doğrulandı' : 'Doğrulanmadı';
}

function wire(form, changes, show) {
  const submit = form.querySelector('[type=submit]');
  const saved = form.querySelector('[data-saved]');
  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    if (submit.disabled) return;
    clearErrors(form);
    saved.hidden = true;
    setBusy(submit, true, 'Kaydediliyor…');
    try {
      const body = { phone: current.phone, securityAlerts: current.securityAlerts, ...changes() };
      const result = await call('/api/account/contact', { method: 'PUT', body });
      if (result.ok) {
        fill(result.data);
        show(result.data);
        showName(result.data);
        saved.hidden = false;
      } else {
        showProblem(form, result);
      }
    } catch {
      showAlert(form, NETWORK_ERROR);
    }
    setBusy(submit, false);
  });
}

const showPhone = (profile) => { phoneForm.phone.value = profile.phone || ''; };
const showAlerts = (profile) => { alertsForm.securityAlerts.checked = profile.securityAlerts; };
wire(phoneForm, () => ({ phone: phoneForm.phone.value }), showPhone);
wire(alertsForm, () => ({ securityAlerts: alertsForm.securityAlerts.checked }), showAlerts);

submits.forEach((submit) => { submit.disabled = true; }); // until the current values are shown, saving would overwrite them with blanks
const profile = await initAccountPage();
if (profile) {
  fill(profile);
  showPhone(profile);
  showAlerts(profile);
  submits.forEach((submit) => { submit.disabled = false; });
}
