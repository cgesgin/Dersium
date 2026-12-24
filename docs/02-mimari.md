# 2. Mimari Genel Bakış

## Yaklaşım: Modüler Monolit

Platform **tek bir ASP.NET Core uygulaması** olarak geliştirilir ve tek parça halinde dağıtılır. Arayüz (HTML, JavaScript, Tailwind CSS) ayrı bir proje değildir; aynı uygulamanın `wwwroot/` klasöründen sunulur.

Monolit içinde iş alanları **modüllere** ayrılır. Her modül kendi klasöründe, kendi servisleri, uç noktaları ve veritabanı şemasıyla yaşar. Bu sayede:

- Tek dağıtım birimi, tek süreç → basit işletim ve hata ayıklama.
- Net modül sınırları → bakım kolaylığı; gerekirse ileride bir modül ayrı servise çıkarılabilir.
- Mikroservis, mesaj kuyruğu veya dağıtık altyapı **yoktur** (erken karmaşıklıktan kaçınılır).

## Klasör yapısı

```text
.
├── SchoolPlatform.slnx            # Çözüm dosyası
├── global.json                    # .NET SDK sürüm politikası
├── Directory.Build.props          # Ortak derleme ayarları (net10.0, nullable, analizörler)
├── Directory.Packages.props       # Merkezi NuGet sürüm yönetimi
├── dotnet-tools.json              # Yerel .NET araçları (dotnet-ef)
├── docs/                          # Türkçe dokümantasyon
├── scripts/                       # Geliştirme betikleri (PowerShell)
├── tools/bin/                     # İndirilen araçlar, ör. Tailwind CLI (git'e eklenmez)
├── tests/
│   └── SchoolPlatform.Tests/      # Entegrasyon testleri (xUnit v3, WebApplicationFactory)
└── src/
    └── SchoolPlatform/            # Tek ASP.NET Core uygulaması
        ├── Program.cs             # Uygulama giriş noktası: yapılandırma, DI, HTTP hattı
        ├── appsettings.json               # Varsayılan / production ayarları (gizli bilgi içermez)
        ├── appsettings.Development.json   # Geliştirme ayarları
        ├── appsettings.Local.example.json # Yerel gizli ayarlar için örnek
        ├── Infrastructure/        # Paylaşılan teknik altyapı
        │   ├── Persistence/       # EF Core, SQL Server, PlatformDbContext, modül DbContext kaydı
        │   ├── Security/          # CSRF, güvenlik başlıkları, yerel yönlendirme, Data Protection, hız sınırı
        │   ├── Health/            # Sağlık kontrolü uç noktaları
        │   └── Logging/           # Kaynak üretimli log mesajları
        ├── SharedKernel/
        │   ├── Modules/           # Modül sözleşmesi (IModule) ve kayıt yardımcıları
        │   └── Validation/        # Ortak e-posta / telefon biçim kontrolleri (ContactFormats)
        ├── Modules/
        │   ├── Authentication/    # Identity, giriş/çıkış, oturumlar, 2FA ("auth" şeması)
        │   ├── Schools/           # Okullar, üyelikler, roller, davetler, başvurular ("schools" şeması)
        │   └── Site/              # Tanıtım sitesi ve iletişim mesajları ("site" şeması) – bkz. docs/08-tanitim-sitesi.md
        ├── Pages/                 # Sunucunun sunduğu HTML sayfaları; Pages/_partials/ ortak parçalar (üst menü, alt bilgi)
        ├── Styles/
        │   └── app.css            # Tailwind CSS kaynak dosyası
        └── wwwroot/               # Herkese açık statik dosyalar
            ├── js/                # Düz JavaScript (theme-init.js, site.js, lib/*.js, pages/*.js)
            ├── fonts/             # Inter (woff2, OFL lisansı)
            └── css/app.css        # ÜRETİLİR (Tailwind çıktısı, git'e eklenmez)
```

`wwwroot/` altındaki her dosya herkese açıktır. Erişim kuralı gereken sayfalar (`/dashboard` gibi) `Pages/` klasöründe durur ve modül uç noktaları tarafından, yetki kontrolünden sonra sunulur.

Yeni iş modülleri eklendiğinde yapı şöyle büyür (henüz oluşturulmadı):

```text
src/SchoolPlatform/Modules/
├── Authentication/  # mevcut – bkz. docs/06-kimlik-dogrulama.md
├── Schools/         # ör. SchoolsModule : IModule, kendi DbContext'i ve "schools" şeması
└── Students/
```

## Katmanlar ve sorumluluklar

| Bölüm | Sorumluluk |
|---|---|
| `Program.cs` | Kompozisyon kökü: yapılandırma kaynakları, servis kayıtları, ara katman (middleware) sırası. İş kuralı içermez. |
| `Infrastructure/` | Modüllerin ortak kullandığı teknik altyapı (veritabanı, güvenlik, sağlık kontrolü, loglama). |
| `SharedKernel/` | Modüller arası paylaşılan sözleşmeler. İş mantığı içermez. |
| `Modules/<Ad>/` | Her iş alanı; kendi servisleri, uç noktaları ve veri erişimi. İlk modül: `Authentication`. |
| `wwwroot/` + `Pages/` + `Styles/` | Arayüz: HTML, düz JS ve Tailwind CSS. |

### HTTP hattı (middleware) sırası

vekil sunucu başlıkları (yalnızca ayarlıysa) → `ExceptionHandler/HSTS/HTTPS` → güvenlik başlıkları → `StatusCodePages` → statik dosyalar (`wwwroot`) → `Authentication` → `Authorization` → `RateLimiter` → uç noktalar (sağlık, CSRF belirteci, modüller).

### Modül sözleşmesi

Her modül `SchoolPlatform.SharedKernel.Modules.IModule` arayüzünü uygular:

```csharp
public sealed class StudentsModule : IModule
{
    public string Name => "Students";
    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { /* ... */ }
    public void MapEndpoints(IEndpointRouteBuilder endpoints) { /* ... */ }
}
```

ve `Program.cs` içinde açıkça kaydedilir:

```csharp
builder.Services.AddModules(builder.Configuration, new StudentsModule());
```

**Modül kuralları (ileriki fazlar için):**

- Bir modül başka bir modülün iç sınıflarına veya tablolarına doğrudan erişmez; yalnızca açıkça yayımlanmış arayüzleri kullanır.
- Her modül kendi SQL şemasına sahip olur (ör. `students`). Platform düzeyindeki veriler `platform` şemasındadır.
- Modül DbContext'i paylaşılan bağlantı dizesiyle `services.AddSqlServerDbContext<TContext>(configuration, "<şema>")` ile kaydedilir; migration geçmişi de modülün şemasında tutulur (ör. `auth.__EFMigrationsHistory`).

## Çok kiracılı (multi-tenant) yapıya hazırlık

Faz 0'da çok kiracılık **uygulanmadı**, yalnızca önü açık bırakıldı:

- **Merkezi platform verisi** (`PlatformDbContext`, `platform` şeması): ileride okul (kiracı) kataloğu, abonelikler gibi merkezi bilgiler burada tutulacak.
- **Okul verisi**: modül DbContext'lerinde tutulacak. Kiracı izolasyonu için değerlendirilecek seçenekler:
  1. Paylaşılan veritabanı + `TenantId` sütunu + EF Core global query filter (başlangıç için önerilen),
  2. Okul başına ayrı şema,
  3. Okul başına ayrı veritabanı (yüksek izolasyon gerektiren okullar için).
- Kiracı çözümleme (alt alan adı, başlık vb.) ileride bir ara katman olarak eklenecek.
- **Kullanıcı hesapları** (`auth.Users`) platform genelindedir ve okula bağlı değildir; bir kullanıcı ileride üyelik kayıtlarıyla birden çok okula bağlanabilecek (bkz. [Kimlik doğrulama](06-kimlik-dogrulama.md)).

## Yapılandırma

Ayar kaynakları (düşükten yükseğe öncelik):

1. `appsettings.json` – varsayılanlar (production güvenli, gizli bilgi yok)
2. `appsettings.{Ortam}.json` – ör. `Development`
3. `appsettings.Local.json` – yalnızca Development, **git'e eklenmez**
4. User Secrets – yalnızca Development
5. `.env` – gizli ayarlar, **git'e eklenmez**; şablonu `.env.example`. Development'ta depo kökünden (veya proje klasöründen), yayında yalnızca uygulama klasöründen okunur; `Testing` ortamında hiç okunmaz
6. Ortam değişkenleri (ör. `ConnectionStrings__PlatformDatabase`)
7. Komut satırı argümanları

Ayarlar *Options* deseniyle tiplenir ve doğrulanır (ör. `DatabaseOptions`, başlangıçta `ValidateOnStart`).

## Loglama

- Yerleşik `Microsoft.Extensions.Logging` kullanılır (ek bağımlılık yok).
- **Development:** tek satırlı, okunabilir konsol çıktısı; EF Core SQL komutları görünür (parametre değerleri gizli: `EnableSensitiveDataLogging=false`).
- **Production:** yapılandırılmış **JSON** konsol çıktısı (UTC zaman damgası) – log toplama sistemlerine uygun.
- Log mesajları `[LoggerMessage]` kaynak üretimiyle tanımlanır (yüksek performans, analizör uyumlu).

## Sağlık kontrolleri

| Uç nokta | Amaç |
|---|---|
| `GET /health/live` | Süreç ayakta mı? (bağımlılık kontrolü yok) |
| `GET /health/ready` | Bağımlılıklar hazır mı? (SQL Server bağlantısı) |

Hata ayrıntıları yalnızca Development ortamında yanıta eklenir.

## Ortamlar

| | Development | Production |
|---|---|---|
| Hata sayfası | Developer exception page | ProblemDetails (`UseExceptionHandler`) |
| HTTPS | İsteğe bağlı (`https` profili) | HSTS + HTTPS yönlendirmesi |
| Eksik ayar | Uygulama başlar | Uygulama başlamaz ([Yayına alma](10-yayina-alma.md)) |
| Log formatı | simple | json |
| Bağlantı dizesi | `appsettings.Development.json` / Local / User Secrets | Yalnızca ortam değişkeni / gizli anahtar deposu |
| CSS | Küçültülmemiş | `--minify` (Release derlemesi) |
| Çerezler | `Secure` değil (yalnızca yerel HTTP) | `Secure` + `__Host-` öneki (`Security:RequireSecureCookies`) |

`Testing` ortamı (otomatik testler) Production ayarlarını kullanır; yalnızca bağlantı dizesi ve hız sınırı test tarafından verilir.
