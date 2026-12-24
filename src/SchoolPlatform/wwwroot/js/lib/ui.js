// Shared form helpers for the Dersium screens (plain JavaScript, no framework).
// Field errors are rendered next to their inputs and linked with aria-describedby / aria-invalid.

import { apiRequest, resetCsrfToken } from './api.js';

export const NETWORK_ERROR = 'Sunucuya ulaşılamadı. İnternet bağlantınızı kontrol edip tekrar deneyin.';
export const GENERIC_ERROR = 'Beklenmeyen bir hata oluştu. Lütfen tekrar deneyin.';

/** Removes every field error and the form-level alert inside `root`. */
export function clearErrors(root) {
  root.querySelectorAll('[data-error-for]').forEach((el) => el.remove());
  root.querySelectorAll('[aria-invalid="true"]').forEach((el) => {
    el.removeAttribute('aria-invalid');
    const describedBy = (el.getAttribute('aria-describedby') || '').split(' ').filter((id) => !id.endsWith('-error'));
    if (describedBy.length) el.setAttribute('aria-describedby', describedBy.join(' '));
    else el.removeAttribute('aria-describedby');
  });
  const alert = root.querySelector('[data-form-alert]');
  if (alert) {
    alert.hidden = true;
    alert.textContent = '';
  }
}

/** Shows a message under one field. `name` is the field's `name` attribute. Returns the field. */
export function setFieldError(root, name, message) {
  const field = root.querySelector(`[name="${name}"]`);
  if (!field) return null;
  const errorId = `${field.id || name}-error`;
  const error = document.createElement('p');
  error.className = 'ds-error';
  error.id = errorId;
  error.dataset.errorFor = name;
  error.textContent = message;
  const container = field.closest('[data-field]') || field.parentElement;
  container.appendChild(error);
  field.setAttribute('aria-invalid', 'true');
  const describedBy = (field.getAttribute('aria-describedby') || '').split(' ').filter(Boolean);
  describedBy.push(errorId);
  field.setAttribute('aria-describedby', describedBy.join(' '));
  return field;
}

/** Shows `errors` ({ field: [messages] } or { field: message }); focuses the first invalid field. */
export function showFieldErrors(root, errors) {
  let first = null;
  for (const [name, messages] of Object.entries(errors || {})) {
    const message = Array.isArray(messages) ? messages[0] : messages;
    const field = setFieldError(root, name, message);
    if (field && !first) first = field;
  }
  if (first) first.focus();
  return first !== null;
}

/** Shows a form-level message in the element marked with data-form-alert (role="alert"). */
export function showAlert(root, message) {
  const alert = root.querySelector('[data-form-alert]');
  if (!alert) return;
  alert.textContent = message;
  alert.hidden = false;
}

/** Puts a submit button into a loading state (disabled + aria-busy + loading text). */
export function setBusy(button, busy, busyText) {
  if (!button) return;
  if (busy) {
    button.dataset.label = button.textContent;
    button.textContent = busyText || 'Lütfen bekleyin…';
    button.disabled = true;
    button.setAttribute('aria-busy', 'true');
  } else {
    if (button.dataset.label) button.textContent = button.dataset.label;
    button.disabled = false;
    button.removeAttribute('aria-busy');
  }
}

/**
 * Handles a failed API response in a form: validation errors go to their fields; any other
 * problem's Turkish `detail` is shown as the form alert. Returns the problem `code`.
 */
export function showProblem(root, result, fieldMap) {
  const data = result?.data;
  if (data?.errors) {
    const mapped = {};
    for (const [key, value] of Object.entries(data.errors)) {
      const camel = key.charAt(0).toLowerCase() + key.slice(1);
      mapped[fieldMap?.[camel] || camel] = value;
    }
    const shown = showFieldErrors(root, mapped);
    if (!shown) showAlert(root, data.detail || GENERIC_ERROR);
    return data.code || 'validation';
  }
  showAlert(root, data?.detail || GENERIC_ERROR);
  return data?.code;
}

/** Reads a secret token from the URL fragment (#t=…) and removes it from the address bar/history. */
export function takeFragmentToken() {
  const params = new URLSearchParams(window.location.hash.slice(1));
  const token = params.get('t');
  if (token) {
    sessionTokenFallback.value = token;
    history.replaceState(null, '', window.location.pathname + window.location.search);
  }
  return token || sessionTokenFallback.value;
}

// In-memory only: the token is never written to localStorage/sessionStorage.
const sessionTokenFallback = { value: null };

/** Wires every "Göster/Gizle" password toggle (button[data-reveal="inputId"]). */
export function wirePasswordToggles(root = document) {
  root.querySelectorAll('[data-reveal]').forEach((button) => {
    const input = document.getElementById(button.dataset.reveal);
    if (!input) return;
    button.setAttribute('aria-controls', input.id);
    button.setAttribute('aria-pressed', 'false');
    button.addEventListener('click', () => {
      const show = input.type === 'password';
      input.type = show ? 'text' : 'password';
      button.textContent = show ? 'Gizle' : 'Göster';
      button.setAttribute('aria-pressed', String(show));
      button.setAttribute('aria-label', show ? 'Şifreyi gizle' : 'Şifreyi göster');
    });
  });
}

/** Wires logout buttons/links (data-logout). */
export function wireLogout(root = document) {
  root.querySelectorAll('[data-logout]').forEach((el) => {
    el.addEventListener('click', async (event) => {
      event.preventDefault();
      el.setAttribute('aria-disabled', 'true');
      try {
        await apiRequest('/api/auth/logout', { method: 'POST' });
      } catch {
        // The server session may still be valid; the login page shows the real state.
      }
      resetCsrfToken();
      window.location.replace('/login');
    });
  });
}

/** Creates an element with text (never innerHTML for server data). */
export function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined && text !== null) node.textContent = text;
  return node;
}

/** Shows exactly one of the elements matched by `selector` (by data attribute value). */
export function showOnly(selector, attribute, value) {
  document.querySelectorAll(selector).forEach((node) => {
    node.hidden = node.getAttribute(attribute) !== value;
  });
}

const dateFormat = new Intl.DateTimeFormat('tr-TR', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Europe/Istanbul' });

const dayFormat = new Intl.DateTimeFormat('tr-TR', { dateStyle: 'long', timeZone: 'Europe/Istanbul' });

/** Date without the time ("16 Aralık 2026"). */
export const formatDay = (value) => dayFormat.format(new Date(value));

const relativeFormat = new Intl.RelativeTimeFormat('tr-TR', { numeric: 'auto' });

/** "az önce", "5 dakika önce", "2 saat önce", "dün", "3 gün önce". */
export function formatAgo(value) {
  const minutes = Math.floor((Date.now() - new Date(value)) / 60000);
  if (minutes < 1) return 'az önce';
  if (minutes < 60) return relativeFormat.format(-minutes, 'minute');
  if (minutes < 1440) return relativeFormat.format(-Math.floor(minutes / 60), 'hour');
  return relativeFormat.format(-Math.floor(minutes / 1440), 'day');
}

export function formatDate(value) {
  try {
    return dateFormat.format(new Date(value));
  } catch {
    return '';
  }
}
