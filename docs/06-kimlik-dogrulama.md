# 6. Kimlik Doğrulama (Authentication)

Faz 1 ile eklenen `Authentication` modülü; ASP.NET Core Identity tabanlı kullanıcı hesaplarını, çerez (cookie) ile oturum açmayı, oturum kapatmayı, oturum durumu uç noktasını ve giriş + geçici panel sayfalarını içerir.

> **Kapsam dışı (sonraki fazlar):** roller, izinler, okul/platform düzeyi yetkilendirme, okul seçimi, okul üyelikleri, kayıt (registration), parola sıfırlama e-postası, e-posta doğrulama, iki aşamalı doğrulama, sosyal giriş.

## 6.1 Mimari

```text
src/SchoolPlatform/
├── Modules/Authentication/
│   ├── AuthenticationModule.cs      # IModule: Identity, çerez, oturum, hız sınırı ve uç nokta kayıtları
│   ├── AuthenticationSettings.cs    # "Authentication" ayar bölümü
│   ├── Domain/
│   │   ├── ApplicationUser.cs       # IdentityUser<Guid> + DisplayName, IsActive, CreatedAtUtc, LastLoginAtUtc
│   │   └── UserSession.cs           # Sunucu tarafı oturum kaydı
│   ├── Persistence/
│   │   ├── AuthDbContext.cs         # IdentityUserContext, "auth" şeması
│   │   └── Migrations/              # InitialAuthentication
│   ├── Login/LoginService.cs        # Kimlik bilgisi doğrulama ve oturum açma kuralları
│   ├── Sessions/                    # SessionManager, çerez doğrulaması, süresi dolan oturum temizliği
│   ├── Endpoints/                   # /api/auth/* uç noktaları, /login ve /dashboard sayfaları
│   └── Accounts/                    # Operatör komut satırı aracı (users create/set-active/unlock)
├── Infrastructure/Security/         # CSRF, güvenlik başlıkları, yerel yönlendirme kontrolü, Data Protection
├── Pages/                           # Sunucunun erişim kuralıyla sunduğu sayfalar (login.html, dashboard.html)
└── wwwroot/js/
    ├── lib/api.js                   # fetch sarmalayıcı (CSRF başlığı, aynı köken çerezleri)
    └── pages/login.js, dashboard.js
```

### Kullanıcı modeli ve okullar

- `ApplicationUser` **platform genelinde** bir hesaptır; hiçbir okul bilgisi içermez.
- İleride bir kullanıcının birden çok okula üye olabilmesi için ayrı bir üyelik tablosu (ör. `SchoolMemberships(UserId, SchoolId, Rol…)`) eklenecek. Bu tablo `ApplicationUser`'ı değiştirmeden ona `UserId` üzerinden bağlanır.
- Roller bu fazda yoktur: `IdentityUserContext` kullanıldı (rol tabloları oluşturulmadı). Roller/izinler eklendiğinde ayrı bir migration ile gelecek.

### Veritabanı (`auth` şeması)

| Tablo | İçerik |
|---|---|
| `auth.Users` | Identity kullanıcıları (parola **yalnızca özet/hash** olarak, PBKDF2 – Identity v3 biçimi) |
| `auth.UserClaims`, `auth.UserLogins`, `auth.UserTokens` | Identity'nin standart yardımcı tabloları (şimdilik boş) |
| `auth.UserSessions` | Sunucu tarafı oturumlar (Id, UserId, IsPersistent, CreatedAtUtc, LastSeenAtUtc, ExpiresAtUtc) |
| `auth.__EFMigrationsHistory` | Bu modülün migration geçmişi |

Bağlantı dizesi, mevcut `ConnectionStrings:PlatformDatabase` ayarıdır; ayrı bir bağlantı dizesi yoktur.

## 6.2 Uç noktalar

| Yöntem | Yol | Açıklama | CSRF |
|---|---|---|---|
| `GET` | `/api/security/csrf-token` | CSRF çerezini ayarlar ve istek belirtecini döner: `{ token, headerName }` | – |
| `POST` | `/api/auth/login` | `{ identifier, password, rememberMe, returnUrl }` → `200 { user, redirectUrl }` | Zorunlu |
| `POST` | `/api/auth/logout` | Oturumu sunucuda siler, çerezi geçersiz kılar → `204` | Zorunlu |
| `GET` | `/api/auth/status` | `{ isAuthenticated, user }` (kullanıcı her seferinde veritabanından doğrulanır) | – |
| `GET` | `/login` | Giriş sayfası (oturum açıksa güvenli `returnUrl`'e veya `/dashboard`'a yönlendirir) | – |
| `GET` | `/dashboard` | Geçici panel; **oturum yoksa sunucu** `/login?returnUrl=%2Fdashboard` adresine yönlendirir | – |

Giriş hata yanıtları (`application/problem+json`, `code` alanı ile):

| Durum | HTTP | `code` |
|---|---|---|
| Doğrulama hatası (boş/uzun alan) | 400 | – (`errors` sözlüğü) |
| CSRF belirteci yok/geçersiz | 400 | `csrf_invalid` |
| Kullanıcı yok **veya** parola hatalı (aynı yanıt) | 401 | `invalid_credentials` |
| Hesap pasif (yalnızca parola doğruysa söylenir) | 403 | `account_inactive` |
| Hesap kilitli | 403 | `account_locked` |
| Çok fazla deneme (IP başına) | 429 | `too_many_requests` |

Yanıtlarda yalnızca `userName`, `displayName`, `email` döner. Parola, parola özeti, güvenlik damgası (security stamp), kilit bilgileri vb. **asla** dönmez.

## 6.3 Giriş / çıkış akışı

```text
Tarayıcı (login.js)                         Sunucu
──────────────────                          ──────
GET /api/security/csrf-token  ───────────▶  CSRF çerezi (HttpOnly) + istek belirteci
POST /api/auth/login
  X-CSRF-TOKEN: <belirteç>    ───────────▶  1. CSRF doğrulaması
                                            2. Hız sınırı (IP başına)
                                            3. Sunucu tarafı girdi doğrulaması
                                            4. Kullanıcıyı bul (e-posta: '@' içeriyorsa, aksi halde kullanıcı adı)
                                            5. Kilitli mi? → 403 account_locked (parola denenmez)
                                            6. Parola doğru mu? Değilse hata sayacı ↑ → 401 (5. hatada kilit)
                                            7. Hesap aktif mi? → 403 account_inactive
                                            8. Yeni sunucu oturumu (auth.UserSessions) + şifreli çerez
              ◀───────────  200 { user, redirectUrl }  (redirectUrl yalnızca yerel yol olabilir)
location → /dashboard          ───────────▶  Çerez + oturum kaydı geçerli mi? → sayfa (no-store)
dashboard.js: GET /api/auth/status ──────▶  Kullanıcı DB'den okunur, aktiflik kontrol edilir

"Çıkış yap": yeni CSRF belirteci alınır (belirteç kullanıcıya bağlıdır)
POST /api/auth/logout          ───────────▶  Oturum kaydı silinir + çerez süresi geçmiş olarak yazılır
location → /login
```

**Beni hatırla:** İşaretlenmezse çerez bir *oturum çerezi*dir (tarayıcı kapanınca silinir; sunucuda en fazla `SessionHours` saat, kayan süre). İşaretlenirse çerez `RememberMeDays` gün kalıcıdır (kayan süre).

## 6.4 Yapılandırma

`appsettings.json` (varsayılanlar, production için güvenli):

```json
"Security": {
  "RequireSecureCookies": true,
  "DataProtectionKeysPath": ""
},
"Authentication": {
  "SessionHours": 8,
  "RememberMeDays": 14,
  "MaxFailedAccessAttempts": 5,
  "LockoutMinutes": 15,
  "LoginRateLimitPermits": 10,
  "LoginRateLimitWindowSeconds": 60,
  "SecurityStampValidationMinutes": 5
}
```

| Ayar | Açıklama |
|---|---|
| `Security:RequireSecureCookies` | `true`: çerezler `Secure` ve `__Host-` önekli (yalnızca HTTPS). `appsettings.Development.json` bunu yerel HTTP için `false` yapar. **Production'da `true` kalmalıdır.** |
| `Security:DataProtectionKeysPath` | Çerez şifreleme anahtarlarının klasörü. Production'da ayarlanmalı (aksi halde yeniden başlatmada/birden çok sunucuda oturumlar düşer). |
| `Authentication:SessionHours` | "Beni hatırla" seçilmeyen oturumların süresi (kayan). |
| `Authentication:RememberMeDays` | "Beni hatırla" oturumlarının süresi (kayan). |
| `Authentication:MaxFailedAccessAttempts` / `LockoutMinutes` | Hesap kilidi eşiği ve süresi. |
| `Authentication:LoginRateLimit*` | IP başına giriş denemesi sınırı. |
| `Authentication:SecurityStampValidationMinutes` | Hesap değişikliklerinin (güvenlik damgası) açık oturumlara yansıma aralığı. |

Parola kuralları: en az 10 karakter, büyük harf, küçük harf ve rakam. Kullanıcı adında yalnızca harf, rakam ve `. _ -` kullanılabilir (`@` yok; bu sayede `@` içeren giriş her zaman e-posta kabul edilir). E-posta adresleri benzersizdir.

Ortam değişkeni ile geçersiz kılma örneği: `Authentication__LockoutMinutes=30`, `Security__DataProtectionKeysPath=/var/schoolplatform/keys`.

## 6.5 Veritabanı migration'ı

Bu fazda **bir** migration oluşturuldu: `InitialAuthentication` (`AuthDbContext`). Yalnızca `auth` şemasını, 5 tabloyu ve indeksleri **oluşturur**; mevcut hiçbir tabloyu değiştirmez veya silmez.

```powershell
dotnet tool restore

# Uygulanacak SQL'i önceden görmek için (önerilir)
dotnet ef migrations script --project src/SchoolPlatform --context AuthDbContext --idempotent -o auth.sql

# Veritabanına uygulamak için
dotnet ef database update --project src/SchoolPlatform --context AuthDbContext

# Durumu görmek için
dotnet ef migrations list --project src/SchoolPlatform --context AuthDbContext
```

> Proje artık iki DbContext içerir (`PlatformDbContext`, `AuthDbContext`); `dotnet ef` komutlarında `--context` belirtilmelidir.

Yeni bir kimlik doğrulama migration'ı eklemek için:

```powershell
dotnet ef migrations add <Ad> --project src/SchoolPlatform --context AuthDbContext --output-dir Modules/Authentication/Persistence/Migrations
```

## 6.6 Kullanıcı oluşturma (kayıt ekranı yoktur)

Bu fazda kayıt (registration) yoktur. Geliştirme ve ilk kurulum için yalnızca komut satırı aracı vardır (HTTP üzerinden erişilemez). Parola komut satırı argümanı olarak **verilmez**; gizli olarak sorulur veya standart girdiden okunur:

```powershell
# Kullanıcı oluştur (parola iki kez sorulur)
dotnet run --project src/SchoolPlatform -- users create --username ali.veli --email ali@ornek.com --display-name "Ali Veli"

# Pasif hesap oluştur (pasif hesap testi için)
dotnet run --project src/SchoolPlatform -- users create --username pasif.kullanici --email pasif@ornek.com --active false

# Hesabı pasifleştir (tüm açık oturumları anında sonlandırır) / aktifleştir
dotnet run --project src/SchoolPlatform -- users set-active --user ali.veli --active false

# Kilidi kaldır
dotnet run --project src/SchoolPlatform -- users unlock --user ali.veli
```

Komutlar, uygulamanın normal yapılandırmasını (ortam, bağlantı dizesi) kullanır.

## 6.7 Çalıştırma ve elle test

```powershell
.\scripts\dev.ps1        # veya .\scripts\run.ps1
```

1. <http://localhost:5041/dashboard> adresine gidin → `/login?returnUrl=%2Fdashboard` adresine yönlendirilmelisiniz.
2. Boş formu gönderin → alan hataları görünür.
3. Yanlış parola → "E-posta/kullanıcı adı veya parola hatalı." (olmayan kullanıcıda da aynı mesaj).
4. Doğru bilgilerle giriş → panel; kullanıcı adı ve e-posta görünür.
5. Tarayıcı geliştirici araçları → *Application › Cookies*: `SchoolPlatform.Auth` çerezi `HttpOnly`, `SameSite=Lax`; "Beni hatırla" seçilmediyse *Session*.
6. "Çıkış yap" → giriş sayfası; `/dashboard` tekrar giriş ister.
7. 5 kez yanlış parola → hesap kilitlenir (`users unlock` ile açılır).
8. `users set-active --active false` → açık paneldeki oturum bir sonraki istekte sonlanır.

## 6.8 Otomatik testler

`tests/SchoolPlatform.Tests` (xUnit v3 + `WebApplicationFactory`). Testler gerçek uygulamayı **production benzeri** ayarlarla (`Testing` ortamı: HTTPS, `Secure` + `__Host-` çerezler) bellek içi sunucuda çalıştırır.

```powershell
dotnet test
```

- SQL Server gerektirir. Varsayılan: `.\SQLEXPRESS` + Windows kimlik doğrulaması. Farklı sunucu için (veritabanı adı olmadan):
  `$env:SCHOOLPLATFORM_TEST_SQLSERVER = "Server=localhost,1433;User Id=sa;Password=...;TrustServerCertificate=True"`
- Her test çalıştırması kendine özel `SchoolPlatform_Test_<guid>` veritabanını oluşturur, migration'ları uygular ve sonunda **yalnızca bu veritabanını** siler. Geliştirme veritabanına dokunulmaz.

Kapsanan senaryolar: kullanıcı adı/e-posta ile başarılı giriş, hatalı parola ve olmayan kullanıcı (aynı yanıt), pasif hesap, kilitlenen hesap, hata sayacının sıfırlanması, parolanın hash'lenmiş saklanması, girdi doğrulama, bozuk JSON, açık yönlendirme (open redirect) koruması, hassas alan sızmaması, oturum durumu (açık/kapalı), çıkış ve eski çerezin yeniden kullanılamaması, pasifleştirmede oturumların iptali, yeniden girişte oturum yenilenmesi, eski çerezle giriş, "Beni hatırla" çerez ömrü, CSRF (belirteçsiz, başka tarayıcının belirteci, girişten önceki belirteç), panele oturumsuz erişim, güvenlik başlıkları ve Faz 0 sağlık uç noktaları.

## 6.9 Güvenlik kararları

| Konu | Karar |
|---|---|
| Parola saklama | ASP.NET Core Identity `PasswordHasher` (PBKDF2, salt'lı). Düz metin parola hiçbir yerde saklanmaz veya loglanmaz. |
| Oturum | Şifreli Identity çerezi + **sunucu tarafı oturum kaydı**. Her istekte kaydın varlığı kontrol edilir; çıkış/pasifleştirme/yeniden girişte kayıt silinir, böylece çalınmış çerez kopyaları da geçersiz olur. Her girişte yeni rastgele oturum kimliği üretilir (session fixation'a karşı). |
| Çerez | `HttpOnly`, `SameSite=Lax`, `Secure` + `__Host-` öneki (Development hariç), `Path=/`. JavaScript çereze erişemez; belirteç/parola `localStorage`/`sessionStorage`'da tutulmaz. |
| CSRF | ASP.NET Core Antiforgery: `HttpOnly` + `SameSite=Strict` çerez belirteci ve `X-CSRF-TOKEN` başlığı. Durum değiştiren tüm uç noktalar (`login`, `logout`) zorunlu kılar. Belirteç kullanıcıya bağlıdır; giriş/çıkıştan sonra yenisi alınır. |
| Hesap tespiti (enumeration) | Olmayan kullanıcı ve yanlış parola aynı yanıtı alır; olmayan kullanıcıda da sahte hash doğrulaması yapılarak süre farkı azaltılır. "Pasif hesap" yalnızca parola doğruysa söylenir. |
| Kaba kuvvet | 5 hatalı denemede 15 dk hesap kilidi + IP başına dakikada 10 giriş isteği sınırı. |
| Açık yönlendirme | `returnUrl` sunucuda ve istemcide yalnızca `/` ile başlayan yerel yollar olarak kabul edilir (`//`, `/\`, mutlak URL, kontrol karakterleri reddedilir). |
| Yetkisiz erişim | `/dashboard` sunucu tarafında korunur; istemci tarafı durumuna güvenilmez. API'ler yönlendirme yerine 401/403 döner. |
| Önbellek | Kimlik doğrulama yanıtları ve korunan sayfalar `Cache-Control: no-store`. |
| Güvenlik başlıkları | Sıkı CSP (satır içi script/stil yok), `X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy`, `Permissions-Policy`. |
| Loglar | Giriş denemelerinde kullanıcı adı/e-posta loglanmaz (yanlışlıkla parola yazılmış olabilir); yalnızca kullanıcı kimliği (Guid). Development'ta `EnableSensitiveDataLogging` kapatıldı (parola özetleri SQL loglarına düşmesin). |

## 6.10 Bilinen sınırlamalar

- **Hesap kilidi bilgisi:** Kilitli bir hesap için "kilitlendi" mesajı gösterilir; bu, kilitlenmiş hesapların varlığını dolaylı olarak ortaya koyar (kullanılabilirlik ile tespit koruması arasında bilinçli bir tercih). IP başına hız sınırı bunu yavaşlatır.
- **Hesap kilidi ile hizmet engelleme:** Bir saldırgan bilinen bir hesabı kasıtlı olarak kilitleyebilir (süreli kilit: 15 dk).
- **Hız sınırı bellek içidir** ve sunucu örneği başınadır; birden çok sunucuda veya ters vekil sunucu (reverse proxy) arkasında gerçek istemci IP'si için `ForwardedHeaders` yapılandırması gerekir (henüz yapılmadı).
- **Ters vekil sunucu / TLS sonlandırma:** Production'da HTTPS bir proxy'de sonlandırılıyorsa `ForwardedHeaders` ayarlanmalıdır; aksi halde `Secure` çerezler ve HTTPS yönlendirmesi doğru çalışmaz.
- **Data Protection anahtarları:** `Security:DataProtectionKeysPath` ayarlanmazsa anahtarlar makineye özeldir; birden çok sunucu veya konteyner yeniden başlatmalarında oturumlar düşer. Anahtarlar şimdilik şifrelenmeden saklanır (production'da disk/ACL veya anahtar kasası ile korunmalı).
- Her istekte oturum kaydı için bir veritabanı sorgusu yapılır (son görülme zamanı dakikada en fazla bir kez yazılır). Yük arttığında önbellek eklenebilir.
- Bu madde Faz 1 içindi: parola sıfırlama, 2FA, rol/izin yönetimi ve hesap portalı sonradan eklendi (bkz. [karar kaydı](09-karar-kaydi.md)). Herkese açık kayıt ve ayrı bir e-posta doğrulama ekranı hâlâ yoktur.
- Geliştirme (HTTP) ortamında çerezler `Secure` değildir; bu yalnızca `localhost` içindir.
- Tarayıcı sekmesi simgesi (`favicon.ico`) yoktur; konsolda 404 görünür (işlevsel etkisi yok).
