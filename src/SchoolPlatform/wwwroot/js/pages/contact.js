// Contact page: checks the form in the browser for quick feedback, then sends it to the server,
// which validates it again and stores it. A submission key makes a repeated send (double click,
// retry after a network error) return the stored message instead of creating a second one.
import { apiRequest } from '../lib/api.js';
import { clearErrors, showFieldErrors, showAlert, showProblem, setBusy, NETWORK_ERROR } from '../lib/ui.js';

const form = document.getElementById('contact-form');
const done = document.querySelector('[data-contact-done]');
const submitButton = form.querySelector('button[type="submit"]');
let submissionKey = crypto.randomUUID();

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const PHONE_CHARS = /^[0-9 ()+.-]+$/;

function values() {
  return {
    fullName: form.elements.fullName.value.trim(),
    email: form.elements.email.value.trim(),
    schoolName: form.elements.schoolName.value.trim(),
    phone: form.elements.phone.value.trim(),
    topic: form.elements.topic.value,
    message: form.elements.message.value.trim(),
    kvkkAccepted: form.elements.kvkkAccepted.checked,
  };
}

function validate(v) {
  const errors = {};
  if (v.fullName.length === 0) errors.fullName = 'Adınızı ve soyadınızı girin.';
  else if (v.fullName.length < 2) errors.fullName = 'En az 2 karakter girin.';
  if (v.email.length === 0) errors.email = 'E-posta adresini girin.';
  else if (!EMAIL.test(v.email)) errors.email = 'Geçerli bir e-posta adresi girin.';
  if (v.phone.length > 0) {
    const digits = v.phone.replace(/\D/g, '');
    if (!PHONE_CHARS.test(v.phone) || digits.length < 10 || digits.length > 12) {
      errors.phone = 'Telefon numarasını 05XX XXX XX XX biçiminde girin.';
    }
  }
  if (!v.topic) errors.topic = 'Bir konu seçin.';
  if (v.message.length === 0) errors.message = 'Mesajınızı yazın.';
  else if (v.message.length < 10) errors.message = 'En az 10 karakter girin.';
  if (!v.kvkkAccepted) errors.kvkkAccepted = 'Devam etmek için KVKK Aydınlatma Metni’ni okuduğunuzu işaretleyin.';
  return errors;
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  clearErrors(form);
  const v = values();
  const errors = validate(v);
  if (Object.keys(errors).length > 0) {
    showFieldErrors(form, errors);
    return;
  }

  setBusy(submitButton, true, 'Gönderiliyor…');
  let result;
  try {
    result = await apiRequest('/api/site/contact', { method: 'POST', body: { ...v, submissionKey } });
  } catch {
    setBusy(submitButton, false);
    showAlert(form, NETWORK_ERROR);
    return;
  }
  setBusy(submitButton, false);

  if (result.ok) {
    done.querySelector('[data-done-email]').textContent = v.email;
    form.hidden = true;
    done.hidden = false;
    done.focus();
    return;
  }

  if (result.data?.errors?.submissionKey) submissionKey = crypto.randomUUID();
  showProblem(form, result);
});

done.querySelector('[data-contact-again]').addEventListener('click', () => {
  form.reset();
  clearErrors(form);
  submissionKey = crypto.randomUUID();
  done.hidden = true;
  form.hidden = false;
  form.elements.fullName.focus();
});
