// "İletişim ve bildirimler": phone and security alerts; the sign-in address is read-only.
import { call, initAccountPage, showName } from '../lib/account.js';
import { clearErrors, setBusy, showAlert, showProblem, NETWORK_ERROR } from '../lib/ui.js';

const form = document.getElementById('contact-form');
const saved = document.getElementById('saved');
const submit = form.querySelector('[type=submit]');

function fill(profile) {
  document.getElementById('email').value = profile.email || '';
  form.phone.value = profile.phone || '';
  form.securityAlerts.checked = profile.securityAlerts;
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (submit.disabled) return;
  clearErrors(form);
  saved.hidden = true;
  setBusy(submit, true, 'Kaydediliyor…');
  try {
    const result = await call('/api/account/contact', {
      method: 'PUT',
      body: { phone: form.phone.value, securityAlerts: form.securityAlerts.checked },
    });
    if (result.ok) {
      fill(result.data);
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

submit.disabled = true; // until the current values are shown, saving would overwrite them with blanks
const profile = await initAccountPage();
if (profile) {
  fill(profile);
  submit.disabled = false;
}
