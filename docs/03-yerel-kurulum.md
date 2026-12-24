# 3. Yerel Kurulum ve Çalıştırma

Tüm komutlar depo kök klasöründen, PowerShell'de çalıştırılır.

## 3.1 İlk kurulum (bir kez)

```powershell
# 1) Depoyu klonlayın (uzak depo oluşturulduğunda)
git clone <depo-adresi> school-platform
cd school-platform
git switch develop

# 2) .NET bağımlılıklarını ve yerel araçları geri yükleyin
dotnet restore
dotnet tool restore            # dotnet-ef (EF Core migration aracı)

# 3) Tailwind CSS CLI'yi indirin (tools/bin altına, Node.js gerekmez)
.\scripts\install-tailwind.ps1

# 4) Veritabanı bağlantısı ve API anahtarları (git'e eklenmez) → .env dosyasını doldurun
Copy-Item .env.example .env

# 5) Tabloları oluşturun (her modülün kendi şeması vardır)
dotnet ef database update --project src/SchoolPlatform --context AuthDbContext
dotnet ef database update --project src/SchoolPlatform --context SchoolsDbContext
dotnet ef database update --project src/SchoolPlatform --context SiteDbContext

# 6) İlk kullanıcıyı oluşturun (parola gizli olarak sorulur) → docs/06-kimlik-dogrulama.md
dotnet run --project src/SchoolPlatform -- users create --username admin --email admin@ornek.com --display-name "Yönetici"
```

## 3.2 Uygulamayı çalıştırma

Platform tek bir uygulamadır: sunucu (ASP.NET Core) ve arayüz (HTML/JS/CSS) birlikte başlar.

| Amaç | Komut |
|---|---|
| **Geliştirme modu** (önerilen) – C#/HTML/JS değişikliklerinde otomatik yeniden yükleme + Tailwind izleme | `.\scripts\dev.ps1` |
| Tek seferlik çalıştırma | `.\scripts\run.ps1` |
| Doğrudan .NET komutu | `dotnet run --project src/SchoolPlatform --launch-profile http` |
| HTTPS profiliyle | `dotnet run --project src/SchoolPlatform --launch-profile https` |

Adresler:

- Uygulama: <http://localhost:5041> (HTTPS profili: <https://localhost:7029>)
- Giriş sayfası: <http://localhost:5041/login> · Geçici panel: <http://localhost:5041/dashboard>
- Canlılık: <http://localhost:5041/health/live>
- Hazırlık (veritabanı dahil): <http://localhost:5041/health/ready>

> HTTPS profili ilk kez kullanılırken geliştirme sertifikasına güvenin: `dotnet dev-certs https --trust`

## 3.3 Arayüz (HTML, JavaScript, Tailwind CSS)

| Dosya | Açıklama |
|---|---|
| `src/SchoolPlatform/Pages/` | Erişim kuralı olan sayfalar (`login.html`, `dashboard.html`); sunucu uç noktalarıyla sunulur |
| `src/SchoolPlatform/wwwroot/` | Tarayıcıya doğrudan sunulan HTML ve JS dosyaları (kaynak, git'te) |
| `src/SchoolPlatform/Styles/app.css` | Tailwind giriş dosyası (kaynak, git'te) |
| `src/SchoolPlatform/wwwroot/css/app.css` | **Üretilen** CSS (git'e eklenmez) |

CSS üretimi:

- `dotnet build` / `dotnet run` → CSS **otomatik** üretilir (MSBuild hedefi `BuildTailwindCss`). Release derlemesinde küçültülür (`--minify`).
- `.\scripts\dev.ps1` → Tailwind izleme modunda çalışır; HTML/JS'e yeni sınıf eklediğinizde CSS anında güncellenir.
- Yalnızca CSS üretmek için: `.\scripts\build-css.ps1` (küçültülmüş: `.\scripts\build-css.ps1 -Minify`)
- CSS adımını derlemede atlamak için: `dotnet build -p:SkipTailwind=true`

Tailwind v4 yapılandırma dosyası (`tailwind.config.js`) gerektirmez; tema özelleştirmeleri `Styles/app.css` içinde `@theme { ... }` bloğu ile yapılır. Taranan dosyalar `@source` satırlarıyla belirlenir (`wwwroot` altındaki `.html`/`.js` ve `Pages/` altındaki `.html`).

Sayfalar sıkı bir Content-Security-Policy ile sunulur: **satır içi `<script>`, `<style>` veya `style="..."` kullanmayın**; tüm JS dosyaları `wwwroot/js/` altında ES modülü olarak, stiller Tailwind sınıflarıyla yazılır.

Tailwind sürümünü yükseltmek için `SchoolPlatform.csproj` içindeki `<TailwindVersion>` değerini değiştirin ve `.\scripts\install-tailwind.ps1` çalıştırın.

## 3.4 Derleme ve yayın

```powershell
dotnet build SchoolPlatform.slnx                  # Debug
dotnet build SchoolPlatform.slnx -c Release       # Release (uyarılar hata sayılır)
dotnet publish src/SchoolPlatform -c Release -o publish
```

Yayın çıktısında `appsettings.Local*.json` dosyaları yer almaz. Sunucuya kurulum: [Yayına alma](10-yayina-alma.md).

## 3.4.1 Testler

```powershell
dotnet test                 # tüm testler (Debug)
dotnet test -c Release
```

Testler SQL Server gerektirir (varsayılan `.\SQLEXPRESS`, Windows kimlik doğrulaması; değiştirmek için `SCHOOLPLATFORM_TEST_SQLSERVER` ortam değişkeni). Her çalıştırma geçici bir `SchoolPlatform_Test_<guid>` veritabanı oluşturup sonunda siler. Tarayıcı testleri kurulu Microsoft Edge'i, yoksa Google Chrome'u kullanır (`DERSIUM_TEST_BROWSER=msedge|chrome` ile zorlanabilir). Uçtan uca sistem testleri `tests/SchoolPlatform.Tests/EndToEnd/` altındadır.

Linux'ta Windows kimlik doğrulaması olmadığından bağlantı dizesi parolayla verilir (`Server=localhost,1433;User Id=...;Password=...;TrustServerCertificate=True`). Parolayı depoya yazmayın.

 `global.json` içinde `dotnet test` için Microsoft.Testing.Platform çalıştırıcısı seçilidir. Ayrıntılar: [Kimlik doğrulama › Otomatik testler](06-kimlik-dogrulama.md#68-otomatik-testler).

## 3.5 Betikler (`scripts/`)

| Betik | Görev |
|---|---|
| `install-tailwind.ps1` | Tailwind standalone CLI'yi indirir ve SHA-256 ile doğrular |
| `dev.ps1` | `dotnet watch` + Tailwind izleme modu |
| `run.ps1` | Uygulamayı izleme modu olmadan çalıştırır |
| `build-css.ps1` | Yalnızca Tailwind CSS çıktısını üretir |
| `common.ps1` | Ortak yollar/fonksiyonlar (doğrudan çalıştırılmaz) |

## 3.6 Sık karşılaşılan sorunlar

| Belirti | Çözüm |
|---|---|
| `Tailwind CLI bulunamadı` uyarısı | `.\scripts\install-tailwind.ps1` |
| Sayfa stilsiz görünüyor | CSS üretilmemiş: `dotnet build` veya `.\scripts\build-css.ps1` |
| `/health/ready` → `Unhealthy` | SQL Server'a erişilemiyor veya veritabanı yok → [MSSQL yapılandırması](04-mssql-yapilandirma.md) |
| Girişte 500 / `Invalid object name 'auth.Users'` | Kimlik migration'ı uygulanmamış: `dotnet ef database update --project src/SchoolPlatform --context AuthDbContext` |
| Giriş sayfası "Güvenlik doğrulaması başarısız" | Sayfayı yenileyin (CSRF belirteci/çerezi eski). Sunucu yeniden başlatıldıysa ve `Security:DataProtectionKeysPath` ayarlı değilse çerezler geçersiz olabilir. |
| HTTPS dışı ortamda giriş yapılıyor ama oturum açılmıyor | `Security:RequireSecureCookies=true` iken çerezler yalnızca HTTPS'te gönderilir. Yerelde `http` profili Development ortamında çalışmalıdır. |
| `dotnet ef` "More than one DbContext was found" | `--context AuthDbContext` veya `--context PlatformDbContext` ekleyin |
| `running scripts is disabled` | `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned` |
| Port 5041 kullanımda | `Properties/launchSettings.json` içinde portu değiştirin veya `--urls http://localhost:5050` |
