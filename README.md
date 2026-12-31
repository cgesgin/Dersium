# SchoolPlatform – Okul Yönetim Platformu (SaaS)

Birden fazla bağımsız okula tek bir merkezi altyapı üzerinden hizmet verecek okul yönetim platformu.

> **Durum:** Faz 3 sürüyor. Kimlik doğrulama (2FA dahil), okul başvurusu ve onayı, çoklu okul üyelikleri, rol/izinler, davetler, tanıtım sitesi ve hesap portalı hazır. Yayın ayarları ve denetimleri [Yayına alma](docs/10-yayina-alma.md) belgesinde. Bütün ekranların tasarımı yenilendi ([durum](docs/11-arayuz-tasarim-plani.md)). Öğrenci, ders programı, yoklama ve not modülleri henüz yok.

## Hızlı başlangıç

```powershell
.\scripts\install-tailwind.ps1   # bir kez: Tailwind CLI'yi tools/bin altına indirir
dotnet tool restore              # bir kez: dotnet-ef
Copy-Item .env.example .env      # bir kez: bağlantı dizesi ve API anahtarları (git'e eklenmez)
dotnet ef database update --project src/SchoolPlatform --context AuthDbContext      # kimlik tabloları
dotnet ef database update --project src/SchoolPlatform --context SchoolsDbContext   # okullar, üyelikler, başvurular
dotnet ef database update --project src/SchoolPlatform --context SiteDbContext      # iletişim mesajları
dotnet run --project src/SchoolPlatform -- users create --username admin --email admin@ornek.com   # ilk kullanıcı
.\scripts\run.ps1                # derler, CSS'i üretir ve uygulamayı başlatır
dotnet test                      # otomatik testler (SQL Server gerekir)
```

Tarayıcıda: <http://localhost:5041/login> · Hesap: <http://localhost:5041/hesap> · Sağlık: <http://localhost:5041/health/live>, <http://localhost:5041/health/ready>

## Teknoloji yığını

| Katman | Teknoloji |
|---|---|
| Uygulama | ASP.NET Core (.NET 10 LTS), C# |
| Veritabanı | Microsoft SQL Server + EF Core 10 (`Microsoft.EntityFrameworkCore.SqlServer`) |
| Kimlik doğrulama | ASP.NET Core Identity (çerez tabanlı, sunucu tarafı oturumlar) |
| Testler | xUnit v3 + `Microsoft.AspNetCore.Mvc.Testing` (Microsoft.Testing.Platform) |
| Arayüz | HTML, düz JavaScript (ES modülleri), Tailwind CSS v4 (standalone CLI) |
| Sürüm kontrolü | Git (`main`, `develop`) |

Tek bir ASP.NET Core projesinden oluşan **modüler monolit**: sunucu kodu ve statik arayüz dosyaları aynı uygulamada yer alır ve birlikte dağıtılır.

## Dokümantasyon

1. [Geliştirme ortamı gereksinimleri](docs/01-gelistirme-ortami.md)
2. [Mimari genel bakış](docs/02-mimari.md)
3. [Yerel kurulum ve çalıştırma](docs/03-yerel-kurulum.md)
4. [MSSQL yapılandırması](docs/04-mssql-yapilandirma.md)
5. [Git dal (branch) iş akışı](docs/05-git-is-akisi.md)
6. [Kimlik doğrulama](docs/06-kimlik-dogrulama.md)
7. [Faz 3 analizi ve planı](docs/07-faz3-analiz-ve-plan.md)
8. [Tanıtım sitesi](docs/08-tanitim-sitesi.md)
9. [Karar kaydı ve yol haritası](docs/09-karar-kaydi.md)
10. [Yayına alma](docs/10-yayina-alma.md)
11. [Kullanıcı deneyimi ve arayüz planı](docs/11-arayuz-tasarim-plani.md)
12. [Tipografi ve düzen planı](docs/12-tipografi-ve-duzen-plani.md)
13. [Eksik sayfalar ve arayüzün tamamlanması](docs/13-eksik-sayfalar-plani.md)
