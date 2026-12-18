import { apiRequest, resetCsrfToken, safeLocalPath } from '../lib/api.js';
import { clearErrors, showFieldErrors, showAlert, showProblem, setBusy, wirePasswordToggles, NETWORK_ERROR } from '../lib/ui.js';

const form = document.getElementById('login-form');
const identifier = document.getElementById('identifier');
const password = document.getElementById('password');
const rememberMe = document.getElementById('remember-me');
const submit = document.getElementById('submit-button');
const notice = document.getElementById('notice');

const query = new URLSearchParams(window.location.search);
const returnUrl = safeLocalPath(query.get('returnUrl'), null);

const NOTICES = {
  reset: 'Şifreniz güncellendi. Yeni şifrenizle giriş yapabilirsiniz.',
  expired: 'Oturumunuzun süresi doldu. Lütfen yeniden giriş yapın.',
};
const noticeKey = query.get('reset') ? 'reset' : query.get('expired') ? 'expired' : null;
if (noticeKey) {
  notice.textContent = NOTICES[noticeKey];
  notice.hidden = false;
}

wirePasswordToggles();

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (submit.disabled) return;
  clearErrors(form);

  const errors = {};
  const id = identifier.value.trim();
  if (!id) errors.identifier = 'E-posta adresinizi veya kullanıcı adınızı girin.';
  else if (id.length > 256) errors.identifier = 'En fazla 256 karakter girebilirsiniz.';
  if (!password.value) errors.password = 'Şifrenizi girin.';
  else if (password.value.length > 128) errors.password = 'Şifre en fazla 128 karakter olabilir.';
  if (showFieldErrors(form, errors)) return;

  setBusy(submit, true, 'Giriş yapılıyor…');
  let leaving = false;
  try {
    const result = await apiRequest('/api/auth/login', {
      method: 'POST',
      body: { identifier: id, password: password.value, rememberMe: rememberMe.checked, returnUrl },
    });
    if (result.ok) {
      leaving = true;
      resetCsrfToken();
      password.value = '';
      window.location.assign(safeLocalPath(result.data?.redirectUrl, '/dashboard'));
      return;
    }
    if (result.status === 429) {
      showAlert(form, 'Çok fazla deneme yapıldı. Lütfen biraz bekleyip tekrar deneyin.');
    } else {
      showProblem(form, result);
    }
    if (result.status === 401) {
      password.value = '';
      password.focus();
    }
  } catch {
    showAlert(form, NETWORK_ERROR);
  } finally {
    if (!leaving) setBusy(submit, false);
  }
});

identifier.focus();
