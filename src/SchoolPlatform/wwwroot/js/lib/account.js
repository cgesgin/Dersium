// Shared by the account portal pages (/hesap…): header, sign-out and session-aware requests.
import { apiRequest } from './api.js';
import { wireTabs } from './tabs.js';
import { wireLogout, GENERIC_ERROR, NETWORK_ERROR } from './ui.js';

/** Like apiRequest, but an expired session leads to the sign-in page. */
export async function call(path, options) {
  const result = await apiRequest(path, options);
  if (result.status === 401) window.location.assign('/login?expired=1');
  return result;
}

/** Shows a message above the page content; without a result it is a network error. */
export function pageError(result) {
  const box = document.getElementById('page-alert');
  box.textContent = result ? result.data?.detail || GENERIC_ERROR : NETWORK_ERROR;
  box.hidden = false;
}

export function clearPageError() {
  document.getElementById('page-alert').hidden = true;
}

export function showName(profile) {
  const words = (profile.displayName || profile.userName).trim().split(/\s+/);
  const initials = [words[0], words.length > 1 ? words.at(-1) : ''].map((word) => word.charAt(0)).join('').toLocaleUpperCase('tr');
  document.querySelectorAll('[data-user-name]').forEach((node) => { node.textContent = profile.displayName; });
  document.querySelectorAll('[data-user-initials]').forEach((node) => { node.textContent = initials; });
}

/** GET that reports its own errors; resolves to the data or null. */
export async function load(path) {
  try {
    const result = await call(path);
    if (result.ok) return result.data;
    pageError(result);
  } catch {
    pageError();
  }
  return null;
}

/** Wires the header and the tabs, and returns the signed-in user's profile (null when it could not be loaded). */
export async function initAccountPage() {
  wireLogout();
  wireTabs();
  // On a phone the menu scrolls sideways: bring the current page into view.
  const nav = document.querySelector('.ds-account-nav');
  nav.scrollLeft = nav.querySelector('[aria-current]').offsetLeft - nav.offsetLeft - 16;
  const profile = await load('/api/account/profile');
  if (profile) showName(profile);
  return profile;
}
