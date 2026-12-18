import { apiRequest, safeLocalPath } from '../lib/api.js';
import { clearErrors, showFieldErrors, showAlert, showProblem, setBusy, showOnly, takeFragmentToken, wirePasswordToggles, NETWORK_ERROR, GENERIC_ERROR } from '../lib/ui.js';

const TOKEN_CODES = new Set(['token_invalid', 'token_expired', 'token_used']);
const token = takeFragmentToken(); // from #t=…, removed from the address bar immediately
const form = document.getElementById('reset-form');
const password = document.getElementById('password');
const confirm = document.getElementById('password-confirm');
const submit = document.getElementById('submit-button');

wirePasswordToggles();

function invalid(message) {
  document.getElementById('invalid-text').textContent = message;
  showOnly('[data-view]', 'data-view', 'invalid');
  document.getElementById('invalid-title').focus();
}

async function check() {
  if (!token) {
    invalid('Bu sayfa yalnızca e-postanızdaki şifre bağlantısıyla açılabilir. Bağlantıyı eksiksiz açtığınızdan emin olun veya yeni bir bağlantı isteyin.');
    return;
  }
  try {
    const result = await apiRequest('/api/auth/password/check', { method: 'POST', body: { token } });
    if (result.ok) {
      showOnly('[data-view]', 'data-view', 'form');
      password.focus();
    } else {
      invalid(result.data?.detail || GENERIC_ERROR);
    }
  } catch {
    invalid(NETWORK_ERROR);
  }
}

function validate() {
  const errors = {};
  const value = password.value;
  if (!value) errors.password = 'Yeni şifrenizi girin.';
  else if (value.length < 8) errors.password = 'Şifre en az 8 karakter olmalıdır.';
  else if (!/\p{L}/u.test(value) || !/\d/.test(value)) errors.password = 'Şifre en az bir harf ve bir rakam içermelidir.';
  if (!confirm.value) errors.passwordConfirm = 'Şifreyi tekrar girin.';
  else if (confirm.value !== value) errors.passwordConfirm = 'Şifreler eşleşmiyor.';
  return errors;
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (submit.disabled) return;
  clearErrors(form);
  if (showFieldErrors(form, validate())) return;

  setBusy(submit, true, 'Kaydediliyor…');
  let leaving = false;
  try {
    const result = await apiRequest('/api/auth/password/reset', {
      method: 'POST',
      body: { token, password: password.value, passwordConfirm: confirm.value },
    });
    if (result.ok) {
      leaving = true;
      password.value = '';
      confirm.value = '';
      window.location.assign(safeLocalPath(result.data?.redirectUrl, '/login?reset=1'));
      return;
    }
    if (TOKEN_CODES.has(result.data?.code)) {
      invalid(result.data.detail);
      return;
    }
    if (result.status === 429) showAlert(form, 'Çok fazla deneme yapıldı. Lütfen birkaç dakika sonra tekrar deneyin.');
    else showProblem(form, result);
  } catch {
    showAlert(form, NETWORK_ERROR);
  } finally {
    if (!leaving) setBusy(submit, false);
  }
});

check();
