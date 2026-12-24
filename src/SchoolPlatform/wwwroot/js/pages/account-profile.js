// "Profil": name and title.
import { call, initAccountPage, showName } from '../lib/account.js';
import { clearErrors, setBusy, showAlert, showProblem, NETWORK_ERROR } from '../lib/ui.js';

const form = document.getElementById('profile-form');
const saved = document.getElementById('saved');
const submit = form.querySelector('[type=submit]');

let current; // last saved values, restored by "Vazgeç"

function fill(profile) {
  current = profile;
  form.givenName.value = profile.givenName || '';
  form.familyName.value = profile.familyName || '';
  form.elements.title.value = profile.title || '';
  document.getElementById('user-name-field').value = profile.userName;
}

document.getElementById('profile-cancel').addEventListener('click', () => {
  if (!current) return;
  clearErrors(form);
  saved.hidden = true;
  fill(current);
});

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (submit.disabled) return;
  clearErrors(form);
  saved.hidden = true;
  setBusy(submit, true, 'Kaydediliyor…');
  try {
    const result = await call('/api/account/profile', {
      method: 'PUT',
      body: { givenName: form.givenName.value, familyName: form.familyName.value, title: form.elements.title.value },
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
