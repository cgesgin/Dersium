import { apiRequest, resetCsrfToken, safeLocalPath } from '../lib/api.js';
import { clearErrors, setFieldError, showAlert, showProblem, setBusy, NETWORK_ERROR } from '../lib/ui.js';

const form = document.getElementById('code-form');
const digits = [...form.querySelectorAll('.ds-code-input')];
const fieldset = document.getElementById('code-fieldset');
const recoveryField = document.getElementById('recovery-field');
const recoveryInput = document.getElementById('recovery-code');
const toggleRecovery = document.getElementById('toggle-recovery');
const submit = document.getElementById('submit-button');
const lead = document.getElementById('code-lead');
const appLead = lead.textContent;
let useRecovery = false;

function refresh() {
  digits.forEach((input) => input.classList.toggle('is-filled', input.value !== ''));
}

digits.forEach((input, index) => {
  input.addEventListener('input', () => {
    const value = input.value.replace(/\D/g, '');
    if (value.length > 1) {
      // Pasted or autofilled code: spread it over the boxes.
      value.slice(0, digits.length - index).split('').forEach((char, offset) => { digits[index + offset].value = char; });
      digits[Math.min(index + value.length, digits.length - 1)].focus();
    } else {
      input.value = value;
      if (value && index < digits.length - 1) digits[index + 1].focus();
    }
    refresh();
    if (digits.every((d) => d.value)) form.requestSubmit();
  });
  input.addEventListener('keydown', (event) => {
    if (event.key === 'Backspace' && !input.value && index > 0) {
      digits[index - 1].focus();
      digits[index - 1].value = '';
      refresh();
      event.preventDefault();
    } else if (event.key === 'ArrowLeft' && index > 0) {
      digits[index - 1].focus();
    } else if (event.key === 'ArrowRight' && index < digits.length - 1) {
      digits[index + 1].focus();
    }
  });
  input.addEventListener('paste', (event) => {
    const text = (event.clipboardData?.getData('text') || '').replace(/\D/g, '').slice(0, digits.length);
    if (!text) return;
    event.preventDefault();
    text.split('').forEach((char, i) => { digits[i].value = char; });
    refresh();
    digits[Math.min(text.length, digits.length - 1)].focus();
    if (text.length === digits.length) form.requestSubmit();
  });
});

toggleRecovery.addEventListener('click', () => {
  useRecovery = !useRecovery;
  fieldset.hidden = useRecovery;
  recoveryField.hidden = !useRecovery;
  toggleRecovery.setAttribute('aria-expanded', String(useRecovery));
  toggleRecovery.textContent = useRecovery ? 'Uygulamadaki kodu kullan' : 'Telefonuma erişemiyorum';
  lead.textContent = useRecovery ? 'İki aşamalı doğrulamayı açarken kaydettiğiniz kurtarma kodlarından birini yazın.' : appLead;
  clearErrors(form);
  (useRecovery ? recoveryInput : digits[0]).focus();
});

document.getElementById('other-account').addEventListener('click', async (event) => {
  event.preventDefault();
  try {
    await apiRequest('/api/auth/logout', { method: 'POST' }); // also discards the pending verification
  } catch {
    // ignore: the challenge expires on its own
  }
  window.location.assign('/login');
});

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (submit.disabled) return;
  clearErrors(form);

  const code = useRecovery ? recoveryInput.value.trim() : digits.map((d) => d.value).join('');
  if (useRecovery ? code.length < 5 : code.length !== 6) {
    setFieldError(form, useRecovery ? 'recoveryCode' : 'code', useRecovery ? 'Kurtarma kodunu girin.' : '6 haneli kodun tamamını girin.');
    (useRecovery ? recoveryInput : digits.find((d) => !d.value) || digits[0]).focus();
    return;
  }

  setBusy(submit, true, 'Doğrulanıyor…');
  let leaving = false;
  try {
    const result = await apiRequest('/api/auth/two-factor', { method: 'POST', body: { code } });
    if (result.ok) {
      leaving = true;
      resetCsrfToken();
      window.location.assign(safeLocalPath(result.data?.redirectUrl, '/hesap'));
      return;
    }
    const problem = showProblem(form, result, { code: useRecovery ? 'recoveryCode' : 'code' });
    if (['challenge_expired', 'account_locked', 'account_inactive'].includes(problem)) {
      submit.hidden = true;
      showAlert(form, `${result.data.detail} `);
      const back = document.createElement('a');
      back.href = '/login';
      back.textContent = 'Giriş ekranına dön';
      form.querySelector('[data-form-alert]').appendChild(back);
      return;
    }
    document.getElementById('lock-note').hidden = false;
    digits.forEach((d) => { d.value = ''; });
    recoveryInput.value = '';
    refresh();
    (useRecovery ? recoveryInput : digits[0]).focus();
  } catch {
    showAlert(form, NETWORK_ERROR);
  } finally {
    if (!leaving) setBusy(submit, false);
  }
});

digits[0].focus();
