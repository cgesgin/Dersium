# 4. MSSQL Yapılandırması

## 4.1 Genel bakış

- Sağlayıcı: **`Microsoft.EntityFrameworkCore.SqlServer` 10.0.x** (Microsoft tarafından bakımı yapılan resmi EF Core sağlayıcısı, alttaki sürücü `Microsoft.Data.SqlClient`).
- Bağlantı dizesi adı: **`ConnectionStrings:PlatformDatabase`**
- Ayar sınıfı: `DatabaseOptions` (`Database` bölümü – zaman aşımı, yeniden deneme vb.; gizli bilgi içermez)
- DbContext'ler (aynı veritabanı, aynı bağlantı dizesi, ayrı şemalar):

  | DbContext | Şema | Migration'lar | İçerik |
  |---|---|---|---|
  | `PlatformDbContext` | `platform` | – (henüz yok) | Merkezi platform verisi (henüz tablo yok) |
  | `AuthDbContext` | `auth` | `InitialAuthentication` | Identity kullanıcıları ve oturumlar – bkz. [Kimlik doğrulama](06-kimlik-dogrulama.md) |
- Veritabanına uygulama başlarken bağlanılmaz; bağlantı ilk kullanımda (ve `/health/ready` çağrısında) kurulur. Bu yüzden uygulama, veritabanı yokken de açılır.

## 4.2 Bağlantı dizesi nereden okunur?

| Kaynak | Ne zaman kullanılır | Git'te mi? |
|---|---|---|
| `appsettings.json` | Boş bırakılmıştır | Evet |
| `appsettings.Development.json` | Varsayılan geliştirme: `.\SQLEXPRESS` + **Windows kimlik doğrulaması** (parola yok) | Evet |
| `appsettings.Local.json` | Kişisel/geçici yerel ayar; kullanıcı adı-parola içerebilir | **Hayır** (.gitignore) |
| User Secrets | Parolalı yerel ayar | **Hayır** (kullanıcı profilinde saklanır) |
| Depo kökündeki `.env` | Parolalı yerel ayar için önerilen yöntem; şablon: `.env.example` | **Hayır** (.gitignore) |
| Ortam değişkeni `ConnectionStrings__PlatformDatabase` | Production, CI, Docker | **Hayır** |

> **Kural:** Kullanıcı adı veya parola içeren bağlantı dizeleri **asla** git'e eklenen dosyalara yazılmaz.

## 4.3 Seçenek A – Varsayılan (SQL Server Express, Windows kimlik doğrulaması)

Hiçbir şey yapmanız gerekmez. Varsayılan bağlantı dizesi:

```text
Server=.\SQLEXPRESS;Database=SchoolPlatform_Dev;Trusted_Connection=True;TrustServerCertificate=True
```

Örnek adınız farklıysa (ör. LocalDB veya varsayılan örnek) Seçenek B veya C ile geçersiz kılın:

```text
Server=(localdb)\MSSQLLocalDB;Database=SchoolPlatform_Dev;Trusted_Connection=True
Server=localhost;Database=SchoolPlatform_Dev;Trusted_Connection=True;TrustServerCertificate=True
```

## 4.4 Seçenek B – User Secrets

```powershell
dotnet user-secrets set "ConnectionStrings:PlatformDatabase" "Server=localhost,1433;Database=SchoolPlatform_Dev;User Id=sa;Password=<parola>;TrustServerCertificate=True" --project src/SchoolPlatform
dotnet user-secrets list --project src/SchoolPlatform
```

## 4.5 Seçenek C – `appsettings.Local.json`

```powershell
Copy-Item src/SchoolPlatform/appsettings.Local.example.json src/SchoolPlatform/appsettings.Local.json
# ardından dosyadaki <kullanici> ve <sifre> alanlarını düzenleyin
```

Bu dosya yalnızca **Development** ortamında yüklenir, git tarafından yok sayılır ve yayın çıktısına kopyalanmaz.

## 4.6 Seçenek D – Ortam değişkeni (Production / CI)

```powershell
# Geçerli PowerShell oturumu için
$env:ConnectionStrings__PlatformDatabase = "Server=...;Database=...;User Id=...;Password=...;Encrypt=True"
```

Linux/Docker: `ConnectionStrings__PlatformDatabase=...` (iki alt çizgi `:` yerine geçer). Diğer ayarlar da aynı şekilde geçersiz kılınabilir, ör. `Database__CommandTimeoutSeconds=60`.

## 4.7 `Database` ayarları

| Anahtar | Varsayılan | Açıklama |
|---|---|---|
| `CommandTimeoutSeconds` | 30 | SQL komut zaman aşımı (1–600) |
| `EnableRetryOnFailure` | true | Geçici hatalarda otomatik yeniden deneme |
| `MaxRetryCount` | 5 | En fazla yeniden deneme (0–20) |
| `EnableSensitiveDataLogging` | false (Development: true) | Parametre değerlerini loglar – **production'da kapalı kalmalı** |
| `EnableDetailedErrors` | false (Development: true) | Ayrıntılı EF Core hata mesajları |

## 4.8 Bağlantıyı doğrulama

```powershell
# SQL Server'a erişim (sqlcmd kuruluysa)
sqlcmd -S ".\SQLEXPRESS" -E -C -Q "SELECT @@VERSION"

# Uygulama çalışırken
Invoke-RestMethod http://localhost:5041/health/ready
```

`/health/ready`, veritabanı **mevcut değilse** de `Unhealthy` döner. Veritabanını ve tabloları oluşturmak / güncellemek için:

```powershell
dotnet tool restore
dotnet ef database update --project src/SchoolPlatform --context PlatformDbContext   # veritabanı + platform şeması
dotnet ef database update --project src/SchoolPlatform --context AuthDbContext       # auth şeması (kimlik tabloları)
dotnet ef database update --project src/SchoolPlatform --context SchoolsDbContext    # schools şeması (okullar, üyelikler, başvurular)
dotnet ef database update --project src/SchoolPlatform --context SiteDbContext       # site şeması (iletişim mesajları)
```

> Projede birden fazla DbContext olduğundan `dotnet ef` komutlarında **`--context` zorunludur.**

## 4.9 Migration'lar

Her modül kendi DbContext'i, şeması, migration klasörü ve migration geçmiş tablosuyla gelir:

| DbContext | Migration klasörü | Geçmiş tablosu |
|---|---|---|
| `PlatformDbContext` | `Infrastructure/Persistence/Migrations` (henüz yok) | `platform.__EFMigrationsHistory` |
| `AuthDbContext` | `Modules/Authentication/Persistence/Migrations` | `auth.__EFMigrationsHistory` |

```powershell
# Yeni migration
dotnet ef migrations add <MigrationAdi> --project src/SchoolPlatform --context <DbContext> --output-dir <Migration klasörü>

# Uygulamadan önce SQL'i inceleyin (DROP/ALTER içeriyor mu?)
dotnet ef migrations script --project src/SchoolPlatform --context <DbContext> --idempotent -o migration.sql

# Uygula
dotnet ef database update --project src/SchoolPlatform --context <DbContext>
```

**Kurallar:** Production'a uygulanacak her migration önce SQL betiği olarak incelenir; veri kaybına yol açabilecek (`DropTable`, `DropColumn`, tip daraltma) migration'lar ayrıca onaylanır. Uygulama başlarken otomatik migration **yapılmaz**.

> `sqlcmd` ile `auth` tablolarında veri değiştirecekseniz `-I` (QUOTED_IDENTIFIER ON) parametresini kullanın; Identity'nin filtreli benzersiz indeksleri bunu gerektirir.

## 4.10 SQL Server kurulu değilse

Sistem yazılımı otomatik kurulmaz. Seçenekler:

```powershell
winget install --id Microsoft.SQLServer.2022.Express -e    # SQL Server Express
# veya Visual Studio Installer → "SQL Server Express LocalDB" bileşeni
# veya Docker:
docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=<GüçlüParola!1>" -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest
```
