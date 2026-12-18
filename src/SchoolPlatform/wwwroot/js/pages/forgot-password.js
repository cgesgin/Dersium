import { apiRequest } from '../lib/api.js';
import { clearErrors, showFieldErrors, showAlert, showProblem, setBusy, showOnly, el, NETWORK_ERROR } from '../lib/ui.js';

const form = document.getElementById('forgot-form');
const identifier = document.getElementById('identifier');
const submit = document.getElementById('submit-button');
const sentText = document.getElementById('sent-text');
const resend = document.getElementById('resend-button');
const resendAlert = document.getElementById('resend-alert');
const COOLDOWN_SECONDS = 60; // the server also refuses a new link within this period
let timer = null;
let lastIdentifier = '';

function startCountdown() {
  let remaining = COOLDOWN_SECONDS;
  resend.disabled = true;
  const tick = () => {
    const m = Math.floor(remaining / 60);
    const s = String(remaining % 60).padStart(2, '0');
    resend.textContent = `Yeniden gönder (${m}:${s})`;
    if (remaining-- <= 0) {
      clearInterval(timer);
      resend.disabled = false;
      resend.textContent = 'Yeniden gönder';
    }
  };
  clearInterval(timer);
  tick();
  timer = setInterval(tick, 1000);
}

function showSent(maskedEmail) {
  sentText.replaceChildren();
  if (maskedEmail) {
    sentText.append('Sıfırlama bağlantısını ', el('strong', null, maskedEmail),
      ' adresine gönderdik. Göremiyorsanız gereksiz klasörüne de bakın.');
  } else {
    sentText.append('Sıfırlama bağlantısını hesabınıza kayıtlı e-posta adresine gönderdik. Göremiyorsanız gereksiz klasörüne de bakın.');
  }
  showOnly('[data-view]', 'data-view', 'sent');
  document.title = 'E-postanızı kontrol edin — Dersium';
  document.getElementById('sent-title').focus();
  startCountdown();
}

async function send(value) {
  return apiRequest('/api/auth/password/forgot', { method: 'POST', body: { identifier: value } });
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (submit.disabled) return;
  clearErrors(form);
  const value = identifier.value.trim();
  if (!value) {
    showFieldErrors(form, { identifier: 'E-posta adresinizi veya kullanıcı adınızı girin.' });
    return;
  }
  setBusy(submit, true, 'Gönderiliyor…');
  try {
    const result = await send(value);
    if (result.ok) {
      lastIdentifier = value;
      showSent(result.data?.maskedEmail);
    } else if (result.status === 429) {
      showAlert(form, 'Çok fazla deneme yapıldı. Lütfen birkaç dakika sonra tekrar deneyin.');
    } else {
      showProblem(form, result);
    }
  } catch {
    showAlert(form, NETWORK_ERROR);
  } finally {
    setBusy(submit, false);
  }
});

resend.addEventListener('click', async () => {
  if (resend.disabled || !lastIdentifier) return;
  resendAlert.hidden = true;
  setBusy(resend, true, 'Gönderiliyor…');
  try {
    const result = await send(lastIdentifier);
    setBusy(resend, false);
    if (result.ok) {
      startCountdown();
      return;
    }
    resendAlert.textContent = result.status === 429
      ? 'Çok fazla deneme yapıldı. Lütfen birkaç dakika sonra tekrar deneyin.'
      : result.data?.detail || 'Bağlantı yeniden gönderilemedi. Lütfen tekrar deneyin.';
  } catch {
    setBusy(resend, false);
    resendAlert.textContent = NETWORK_ERROR;
  }
  resendAlert.hidden = false;
});

document.getElementById('try-other').addEventListener('click', () => {
  clearInterval(timer);
  showOnly('[data-view]', 'data-view', 'request');
  document.title = 'Şifremi unuttum — Dersium';
  identifier.select();
  identifier.focus();
});

identifier.focus();
