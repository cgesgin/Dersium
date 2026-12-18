// Geliştirme giriş noktası: yalnızca statik dosyaların ve sağlık uç noktasının çalıştığını doğrular.

const statusElement = document.getElementById('app-status');

async function checkHealth() {
  try {
    const response = await fetch('/health/live', { headers: { Accept: 'application/json' } });
    const report = await response.json();
    statusElement.textContent = report.status;
    statusElement.classList.add(response.ok ? 'text-emerald-700' : 'text-red-700');
  } catch {
    statusElement.textContent = 'erişilemiyor';
    statusElement.classList.add('text-red-700');
  }
}

checkHealth();
