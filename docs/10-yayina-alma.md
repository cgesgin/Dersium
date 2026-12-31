# 10. Yayına alma

Uygulama, eksik veya güvensiz bir ayarla yayında **başlamaz**: hangi ayarların düzeltilmesi gerektiğini yazar ve 1 koduyla çıkar. Denetim `Development` ve `Testing` dışındaki her ortamda çalışır (`Infrastructure/Hosting/ProductionReadiness.cs`).

## 10.1 Sizin sağlamanız gerekenler

- Alan adı ve TLS sertifikası.
- [Resend](https://resend.com) hesabı, orada doğrulanmış bir gönderen alan adı (Resend’in verdiği DNS kayıtlarıyla) ve bir API anahtarı.
- KVKK aydınlatma metni, kullanım koşulları ve destek sayfasının yayımlanmış `https://` adresleri. Metinler bir hukukçu tarafından hazırlanmalı veya onaylanmalıdır.
- SQL Server veritabanı ve yedekleme planı.
- Data Protection anahtarları için kalıcı bir klasör.

## 10.2 Ayarlar

Ayarları ortam değişkeniyle, bir gizli anahtar deposuyla ya da uygulama klasöründeki `.env` dosyasıyla (şablon: `.env.example`) verin; depoya yazmayın. `.env` kullanıyorsanız yalnızca uygulamanın kullanıcısı okuyabilsin (`chmod 600`) ve yeni sürüm kurarken dosyayı koruyun. `ASPNETCORE_*` değişkenleri `.env` içinden okunmaz.

| Ortam değişkeni | Değer |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__PlatformDatabase` | SQL Server bağlantı dizesi |
| `AllowedHosts` | `App__PublicBaseUrl` içindeki alan adı; birden çoksa `;` ile ayrılır. `*` kabul edilmez |
| `App__PublicBaseUrl` | Sitenin `https://` adresi. E-postalardaki bağlantılar buradan üretilir |
| `Security__DataProtectionKeysPath` | Uygulama klasörünün dışında, mutlak yol |
| `Email__Provider` | `Smtp` |
| `Email__FromAddress` | Resend’de doğrulanmış alan adından bir adres |
| `Email__Smtp__Password` | Resend API anahtarı |
| `Email__Smtp__Host`, `Email__Smtp__Port`, `Email__Smtp__UserName` | Varsayılanı Resend’dir (`smtp.resend.com`, 587, `resend`); yalnızca başka sağlayıcı için değiştirin. 465 ve 2465 (örtük TLS) desteklenmez |
| `ReverseProxy__KnownProxies__0` | HTTPS'i sonlandıran vekil sunucunun IP adresi (bkz. 10.4) |

`Security:RequireSecureCookies` ve `Email:Smtp:EnableSsl` varsayılan olarak `true`'dur ve öyle kalmalıdır.

### Yasal metinler

`src/SchoolPlatform/Pages/legal` içindeki KVKK, koşullar ve çerez metinleri taslaktır. Yayından önce:

1. `<mark class="ds-fill">[…]</mark>` ile işaretli yerleri gerçek bilgiyle değiştirin.
2. Metinleri hukukçuya onaylatın, yürürlük tarihini yazın.
3. `<span data-draft>Taslak</span>` işaretini kaldırın.

İşaretlerden biri kalırsa uygulama başlamaz ve dosyanın adını yazar.

## 10.3 Data Protection anahtarları

Oturum çerezleri **ve iki adımlı doğrulama anahtarları** bu klasördeki anahtarlarla şifrelenir. Klasör kaybolursa bütün oturumlar düşer ve kayıtlı doğrulama uygulamaları çalışmaz.

- Klasörü yedekleyin; yeni sürüm kurarken silmeyin. Birden çok sunucu varsa hepsi aynı klasörü kullanmalıdır.
- Anahtarlar klasörde şifrelenmeden durur. Yalnızca uygulamanın kullanıcısına erişim verin (`chmod 700`, Windows'ta ACL) ve veritabanı yedeğinden ayrı saklayın.
- `users …` komutlarını sunucuyla aynı ayarlar ve aynı işletim sistemi kullanıcısıyla çalıştırın. Komutlar, bağlantı dizesi veya anahtar klasörü yoksa çalışmaz.

## 10.4 Ters vekil sunucu ve HTTPS

HTTPS bir vekil sunucuda sonlanıyorsa adresini `ReverseProxy:KnownProxies` (IP) veya `ReverseProxy:KnownNetworks` (`10.0.0.0/8` gibi) ile bildirin. `X-Forwarded-For` ve `X-Forwarded-Proto` yalnızca bu adreslerden kabul edilir; liste boşsa hiç kullanılmaz. Ayar eksikse site sonsuz yönlendirmeye girer, hız sınırı da bütün ziyaretçileri tek IP sayar.

- Önde art arda iki vekil varsa (ör. CDN ve nginx) ikisini de listeye ekleyin ve `ReverseProxy__ForwardLimit=2` verin.
- `ASPNETCORE_FORWARDEDHEADERS_ENABLED` değişkenini **kullanmayın**: başlıkları herkesten kabul eder ve hız sınırı atlatılabilir.
- Uygulamanın kapısını dışarıya açmayın; yalnızca vekil sunucu erişebilsin.

nginx örneği (uygulama `ASPNETCORE_URLS=http://127.0.0.1:5000`):

```nginx
location / {
    proxy_pass http://127.0.0.1:5000;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
}

# Uygulama kapalıyken gösterilen sayfalar: depodaki deploy/nginx klasörünü sunucuya kopyalayın.
error_page 502 504 /502.html;
error_page 503 /503.html;
location = /502.html { root /srv/dersium/hata; internal; }
location = /503.html { root /srv/dersium/hata; internal; }
```

Diğer hataların (400, 403, 404, 429, 500) sayfalarını uygulama gösterir; `proxy_intercept_errors` açmayın. 500 sayfasındaki hata kodu günlükte `Error page shown with code` kaydında bulunur.

`/health/live` ve `/health/ready` HTTP üzerinden de yanıt verir. Yoklama isteğinin `Host` başlığı `AllowedHosts` içinde olmalıdır; aksi halde 400 döner.

## 10.5 İlk kurulum

1. Veritabanını yedekleyin. Üç bağlamın SQL betiğini üretin, inceleyin ve bu sırayla uygulayın:

   ```powershell
   dotnet ef migrations script --project src/SchoolPlatform --context AuthDbContext --idempotent -o 1-auth.sql
   dotnet ef migrations script --project src/SchoolPlatform --context SchoolsDbContext --idempotent -o 2-schools.sql
   dotnet ef migrations script --project src/SchoolPlatform --context SiteDbContext --idempotent -o 3-site.sql
   ```

2. Uygulamayı yayımlayın ve çıktıyı sunucuya kopyalayın: `dotnet publish src/SchoolPlatform -c Release -o publish`.
3. Ayarları verin ve e-postayı sınayın: `dotnet SchoolPlatform.dll email test --to siz@ornek.com`. Gelen kutusunu ve istenmeyen klasörünü kontrol edin.
4. İlk platform yöneticisini oluşturun:

   ```powershell
   dotnet SchoolPlatform.dll users create --username yonetici --email yonetici@ornek.com
   dotnet SchoolPlatform.dll users grant-platform-admin --user yonetici
   dotnet SchoolPlatform.dll users totp-setup --user yonetici
   ```

5. Uygulamayı başlatın.

## 10.6 Yayın sonrası kontrol

- `https://<alan adı>/health/ready` `Healthy` döner.
- `http://` adresi `https://` adresine yönlenir.
- `/kvkk`, `/kosullar` ve `/destek` doğru sayfaları açar.
- Şifre sıfırlama e-postası gelir ve bağlantısı çalışır.
- Uygulama yeniden başlatıldıktan sonra oturum açık kalır.
