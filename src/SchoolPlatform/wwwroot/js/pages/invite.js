// Invitation acceptance (Invite → InvitePassword). School, role and email always come from the
// stored invitation (looked up by the token in the URL fragment); the page cannot change them.
import { apiRequest, resetCsrfToken, safeLocalPath } from '../lib/api.js';
import { clearErrors, showFieldErrors, showAlert, showProblem, setBusy, showOnly, takeFragmentToken, wirePasswordToggles, NETWORK_ERROR, GENERIC_ERROR } from '../lib/ui.js';

const token = takeFragmentToken();
const detailsForm = document.getElementById('details-form');
const passwordForm = document.getElementById('password-form');
const acceptForm = document.getElementById('accept-form');
let invitation = null;

wirePasswordToggles();

function invalid(message) {
  document.getElementById('invalid-text').textContent = message;
  showOnly('.ds-main > [data-view]', 'data-view', 'invalid');
  document.getElementById('invalid-title').focus();
}

// After signing in, come back here with the same invitation (the token stays in the fragment).
function loginUrl() {
  return `/login?returnUrl=${encodeURIComponent(`/invite#t=${token}`)}`;
}

function showStep(step, focus = true) {
  document.querySelectorAll('[data-view="invite"] section[data-step]').forEach((s) => { s.hidden = s.dataset.step !== String(step); });
  const numbered = step === 1 || step === 2;
  document.getElementById('invite-steps').hidden = !numbered;
  document.getElementById('invite-steps-mobile').hidden = !numbered;
  if (numbered) {
    document.querySelectorAll('#invite-steps [data-step-label]').forEach((item) => {
      const n = Number(item.dataset.stepLabel);
      item.dataset.state = n < step ? 'done' : n === step ? 'current' : 'pending';
      if (n === step) item.setAttribute('aria-current', 'step'); else item.removeAttribute('aria-current');
    });
    document.querySelectorAll('#invite-steps-mobile [data-bar]').forEach((bar) => {
      const number = Number(bar.dataset.bar);
      bar.dataset.on = number < step ? 'done' : number === step ? 'current' : '';
    });
    document.getElementById('step-mobile-text').textContent = `Adım ${step} / 2 · ${step === 1 ? 'Bilgileriniz' : 'Şifre'}`;
  }
  // Teacher invitations show the teacher panel on the first step; otherwise the account panel.
  const teacher = step === 1 && invitation?.roleTemplate === 'teacher';
  document.querySelector('[data-panel="teacher"]').hidden = !teacher;
  document.querySelector('[data-panel="account"]').hidden = teacher;
  document.title = `${step === 2 ? 'Şifrenizi belirleyin' : step === 'existing' ? 'Daveti kabul edin' : 'Bilgilerinizi girin'} — Dersium`;
  if (focus) document.getElementById(step === 'existing' ? 'h-existing' : `h-invite${step}`)?.focus();
}

function handleInvitationProblem(result, form) {
  const code = result.data?.code;
  if (['invitation_invalid', 'invitation_expired', 'invitation_cancelled', 'invitation_declined', 'invitation_used'].includes(code)) {
    invalid(result.data.detail);
    return;
  }
  if (code === 'account_exists') {
    // Someone created an account for this address meanwhile: continue with sign-in instead.
    invitation.accountExists = true;
    setupExisting(null);
    return;
  }
  if (result.status === 429) showAlert(form, 'Çok fazla deneme yapıldı. Lütfen birkaç dakika sonra tekrar deneyin.');
  else showProblem(form, result);
}

function setupExisting(status) {
  const text = document.getElementById('existing-text');
  const accept = document.getElementById('accept-button');
  const switchAccount = document.getElementById('switch-account');
  if (status?.isAuthenticated) {
    const same = (status.user?.email || '').toLowerCase() === invitation.email.toLowerCase();
    if (same) {
      text.textContent = `${invitation.schoolName} okuluna ${invitation.roleName} olarak katılmak için daveti kabul edin. Mevcut okullarınız ve rolleriniz değişmez.`;
      accept.hidden = false;
      switchAccount.hidden = true;
    } else {
      text.textContent = `Bu davet ${invitation.email} adresine gönderildi. Şu anda farklı bir hesapla oturumunuz açık; daveti kabul etmek için bu adresin hesabıyla giriş yapın.`;
      accept.hidden = true;
      switchAccount.hidden = false;
    }
  } else {
    text.textContent = `${invitation.email} adresiyle zaten bir Dersium hesabınız var. Giriş yaptığınızda ${invitation.schoolName} hesabınıza eklenir.`;
    accept.textContent = 'Giriş yap ve katıl';
    accept.hidden = false;
    accept.dataset.login = 'true';
  }
  showStep('existing');
}

async function init() {
  if (!token) {
    invalid('Davetinizi kabul etmek için okulunuzdan gelen e-postadaki bağlantıyı açın. Bağlantı yalnızca bir kez ve sınırlı bir süre kullanılabilir.');
    return;
  }
  document.querySelectorAll('[data-login-link]').forEach((a) => { a.href = loginUrl(); });
  try {
    const [lookup, status] = await Promise.all([
      apiRequest('/api/invitations/lookup', { method: 'POST', body: { token } }),
      apiRequest('/api/auth/status'),
    ]);
    if (!lookup.ok) {
      invalid(lookup.status === 429 ? 'Çok fazla deneme yapıldı. Lütfen birkaç dakika sonra tekrar deneyin.' : lookup.data?.detail || GENERIC_ERROR);
      return;
    }
    invitation = lookup.data;
    document.getElementById('school-initials').textContent = invitation.schoolInitials;
    document.getElementById('school-name').textContent = invitation.schoolName;
    document.getElementById('invite-line').textContent = `${invitation.invitedBy} sizi ${invitation.roleName.toLocaleLowerCase('tr-TR')} olarak davet etti`;
    document.getElementById('email').value = invitation.email;
    document.getElementById('username-autofill').value = invitation.suggestedUserName || '';
    if (invitation.suggestedUserName) document.getElementById('userName').value = invitation.suggestedUserName;
    showOnly('.ds-main > [data-view]', 'data-view', 'invite');

    const signedIn = status.ok && status.data?.isAuthenticated;
    document.getElementById('header-login').hidden = Boolean(signedIn);
    if (invitation.accountExists || signedIn) setupExisting(status.data);
    else showStep(1);
  } catch {
    invalid(NETWORK_ERROR);
  }
}

detailsForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  const submit = detailsForm.querySelector('button[type="submit"]');
  if (submit.disabled) return;
  clearErrors(detailsForm);
  const fullName = document.getElementById('fullName').value.trim();
  const userName = document.getElementById('userName').value.trim();
  const errors = {};
  if (!fullName) errors.fullName = 'Ad soyad girin.';
  else if (!fullName.includes(' ')) errors.fullName = 'Ad ve soyadı birlikte girin.';
  if (!userName) errors.userName = 'Kullanıcı adı girin.';
  else if (userName.length < 3) errors.userName = 'Kullanıcı adı en az 3 karakter olmalıdır.';
  if (showFieldErrors(detailsForm, errors)) return;

  setBusy(submit, true, 'Kontrol ediliyor…');
  try {
    const result = await apiRequest('/api/invitations/validate-details', { method: 'POST', body: { token, fullName, userName } });
    if (result.ok) {
      document.getElementById('username-autofill').value = userName;
      showStep(2);
      document.getElementById('password').focus();
    } else {
      handleInvitationProblem(result, detailsForm);
    }
  } catch {
    showAlert(detailsForm, NETWORK_ERROR);
  } finally {
    setBusy(submit, false);
  }
});

document.getElementById('back-button').addEventListener('click', () => showStep(1));

passwordForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  const submit = passwordForm.querySelector('button[type="submit"]');
  if (submit.disabled) return;
  clearErrors(passwordForm);
  const password = document.getElementById('password').value;
  const passwordConfirm = document.getElementById('passwordConfirm').value;
  const termsAccepted = document.getElementById('termsAccepted').checked;
  const errors = {};
  if (!password) errors.password = 'Şifre belirleyin.';
  else if (password.length < 8) errors.password = 'Şifre en az 8 karakter olmalıdır.';
  else if (!/\p{L}/u.test(password) || !/\d/.test(password)) errors.password = 'Şifre en az bir harf ve bir rakam içermelidir.';
  if (!passwordConfirm) errors.passwordConfirm = 'Şifreyi tekrar girin.';
  else if (passwordConfirm !== password) errors.passwordConfirm = 'Şifreler eşleşmiyor.';
  if (!termsAccepted) errors.termsAccepted = 'Devam etmek için Kullanım Koşulları’nı kabul edin ve KVKK Aydınlatma Metni’ni okuduğunuzu işaretleyin.';
  if (showFieldErrors(passwordForm, errors)) return;

  setBusy(submit, true, 'Hesap oluşturuluyor…');
  let leaving = false;
  try {
    const result = await apiRequest('/api/invitations/accept-new', {
      method: 'POST',
      body: {
        token,
        fullName: document.getElementById('fullName').value.trim(),
        userName: document.getElementById('userName').value.trim(),
        password,
        passwordConfirm,
        termsAccepted,
      },
    });
    if (result.ok) {
      leaving = true;
      resetCsrfToken();
      window.location.assign(safeLocalPath(result.data?.redirectUrl, '/hesap'));
      return;
    }
    const errorsFromServer = result.data?.errors;
    if (errorsFromServer && (errorsFromServer.fullName || errorsFromServer.userName)) {
      // Details became invalid (e.g. user name taken meanwhile): go back to step 1.
      showStep(1, false);
      clearErrors(detailsForm);
      showFieldErrors(detailsForm, errorsFromServer);
      return;
    }
    handleInvitationProblem(result, passwordForm);
  } catch {
    showAlert(passwordForm, NETWORK_ERROR);
  } finally {
    if (!leaving) setBusy(submit, false);
  }
});

acceptForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  const submit = document.getElementById('accept-button');
  if (submit.disabled) return;
  if (submit.dataset.login === 'true') {
    window.location.assign(loginUrl());
    return;
  }
  clearErrors(acceptForm);
  setBusy(submit, true, 'Katılınıyor…');
  let leaving = false;
  try {
    const result = await apiRequest('/api/invitations/accept', { method: 'POST', body: { token } });
    if (result.ok) {
      leaving = true;
      window.location.assign(safeLocalPath(result.data?.redirectUrl, '/hesap'));
      return;
    }
    if (result.status === 401) {
      window.location.assign(loginUrl());
      return;
    }
    handleInvitationProblem(result, acceptForm);
  } catch {
    showAlert(acceptForm, NETWORK_ERROR);
  } finally {
    if (!leaving) setBusy(submit, false);
  }
});

document.getElementById('switch-account').addEventListener('click', async () => {
  try {
    await apiRequest('/api/auth/logout', { method: 'POST' });
  } catch {
    // continue to the sign-in page anyway
  }
  resetCsrfToken();
  window.location.assign(loginUrl());
});

init();
