import { apiRequest } from '../lib/api.js';
import { wireLogout } from '../lib/ui.js';

wireLogout();

// Real account data; if a school was added meanwhile, continue to the school selection.
try {
  const result = await apiRequest('/api/schools/memberships');
  if (result.status === 401) {
    window.location.assign('/login?expired=1');
  } else if (result.ok) {
    document.getElementById('user-email').textContent = result.data.email || result.data.displayName;
    if (result.data.schools.length > 0 || result.data.isPlatformAdmin) {
      window.location.replace('/select-school');
    }
  }
} catch {
  // Static guidance still applies without the account details.
}
