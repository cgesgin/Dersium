// Error pages (and other centred single-purpose pages): back, retry, countdown and copy.
import { wireLogout } from '../lib/ui.js';

wireLogout();

/** "Geri dön": the previous page; the link's own address when there is none. */
document.querySelectorAll('[data-back]').forEach((link) => link.addEventListener('click', (event) => {
  if (window.history.length <= 1) return;
  event.preventDefault();
  window.history.back();
}));

// A plain GET of the same address: reload() could send a form again.
const retry = () => window.location.replace(window.location.href);
document.querySelectorAll('[data-retry]').forEach((link) => link.addEventListener('click', (event) => {
  event.preventDefault();
  retry();
}));

document.querySelectorAll('[data-countdown]').forEach((output) => {
  const seconds = Number(output.dataset.countdown);
  const bar = output.closest('.ds-gate-box').querySelector('progress');
  const end = Date.now() + seconds * 1000;
  const timer = window.setInterval(() => {
    const left = Math.max(0, Math.ceil((end - Date.now()) / 1000));
    output.textContent = left >= 60 ? `${Math.floor(left / 60)} dk ${left % 60} sn` : `${left} sn`;
    bar.value = left;
    if (left > 0) return;
    window.clearInterval(timer);
    if (output.dataset.after === 'reload') retry();
    else output.textContent = 'Şimdi deneyebilirsiniz';
  }, 500);
});

document.querySelectorAll('[data-copy]').forEach((button) => button.addEventListener('click', async () => {
  try {
    await navigator.clipboard.writeText(document.getElementById(button.dataset.copy).textContent);
    button.textContent = 'Kopyalandı';
  } catch {
    button.textContent = 'Kodu seçip kopyalayın';
  }
}));
