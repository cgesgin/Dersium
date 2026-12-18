// Small fetch wrapper for the platform's JSON API.
// - Sends cookies only to the same origin (authentication is cookie based; no tokens in JS storage).
// - Adds the CSRF request token to every state-changing request and retries once with a fresh
//   token if the server rejects it (tokens change after login/logout).

const CSRF_ENDPOINT = '/api/security/csrf-token';
const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS']);

let csrfToken = null; // kept in memory only, never in localStorage/sessionStorage

async function readJson(response) {
  const type = response.headers.get('Content-Type') || '';
  if (!type.includes('json')) return null;
  try {
    return await response.json();
  } catch {
    return null;
  }
}

async function getCsrfToken() {
  if (csrfToken) return csrfToken;
  const response = await fetch(CSRF_ENDPOINT, {
    credentials: 'same-origin',
    cache: 'no-store',
    headers: { Accept: 'application/json' },
  });
  if (!response.ok) throw new Error(`CSRF token request failed (${response.status})`);
  csrfToken = await response.json();
  return csrfToken;
}

/** Forget the cached CSRF token (call after login/logout: the token is bound to the user). */
export function resetCsrfToken() {
  csrfToken = null;
}

/**
 * Sends a JSON request. Resolves to { ok, status, data }; rejects only on network errors.
 * @param {string} path
 * @param {{ method?: string, body?: unknown }} [options]
 */
export async function apiRequest(path, { method = 'GET', body } = {}) {
  const upperMethod = method.toUpperCase();
  const isUnsafe = !SAFE_METHODS.has(upperMethod);

  const send = async () => {
    const headers = { Accept: 'application/json' };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    if (isUnsafe) {
      const token = await getCsrfToken();
      headers[token.headerName] = token.token;
    }
    return fetch(path, {
      method: upperMethod,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
      credentials: 'same-origin',
      cache: 'no-store',
    });
  };

  let response = await send();
  let data = await readJson(response);

  if (isUnsafe && response.status === 400 && data?.code === 'csrf_invalid') {
    resetCsrfToken();
    response = await send();
    data = await readJson(response);
  }

  return { ok: response.ok, status: response.status, data };
}

/**
 * Returns `url` only if it is a same-site path ("/x"), otherwise `fallback`.
 * Mirrors the server-side open-redirect check.
 */
export function safeLocalPath(url, fallback) {
  if (typeof url !== 'string' || url.length === 0 || url.length > 2048) return fallback;
  if (url[0] !== '/') return fallback;
  if (url.length > 1 && (url[1] === '/' || url[1] === '\\')) return fallback;
  // eslint-disable-next-line no-control-regex
  if (/[\u0000-\u001f\u007f\\]/.test(url)) return fallback;
  return url;
}
