# 1. Geliştirme Ortamı Gereksinimleri

## Zorunlu

| Araç | Sürüm | Not |
|---|---|---|
| .NET SDK | **10.0.100 veya üzeri** | Proje `net10.0` (LTS) hedefler. `global.json` daha yeni SDK'lara (ör. 11) izin verir. |
| Microsoft SQL Server | 2019+ (Express, Developer, LocalDB veya Docker) | Uygulama veritabanı olmadan da açılır; `/health/ready` o durumda `Unhealthy` döner. Giriş yapmak ve **otomatik testleri** çalıştırmak için gereklidir (testler geçici bir veritabanı oluşturma/silme yetkisi ister). |
| Git | 2.40+ | Sürüm kontrolü. |
| PowerShell | Windows PowerShell 5.1 veya PowerShell 7+ | Geliştirme betikleri (`scripts/`). |

## Gerekmeyenler

- **Node.js / npm gerekmez.** Tailwind CSS, resmi *standalone CLI* ile çalışır. `scripts/install-tailwind.ps1` bu tek dosyalık aracı proje içindeki `tools/bin/` klasörüne indirir (git'e eklenmez, sistem geneline kurulum yapılmaz) ve SHA-256 özetini doğrular.
- TypeScript, React/Vue/Angular veya başka bir frontend çatısı kullanılmaz.

## Önerilen

- Visual Studio 2026, JetBrains Rider veya VS Code (C# Dev Kit)
- SQL Server Management Studio veya Azure Data Studio
- `sqlcmd` (bağlantı testleri için)

## Kurulum komutları (eksikse)

Sistem yazılımları otomatik kurulmaz; gerekirse aşağıdaki komutlarla elle kurun:

```powershell
winget install --id Microsoft.DotNet.SDK.10 -e     # .NET 10 SDK
winget install --id Git.Git -e                      # Git for Windows
winget install --id Microsoft.SQLServer.2022.Express -e   # veya SQL Server Developer / LocalDB
winget install --id Microsoft.Sqlcmd -e             # sqlcmd (isteğe bağlı)
```

## PowerShell betik çalıştırma izni

Betikler engellenirse (`running scripts is disabled`), yalnızca kendi kullanıcınız için izin verin:

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
```

veya tek seferlik: `powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1`

## Faz 0'da tespit edilen ortam (referans makine)

| Bileşen | Durum |
|---|---|
| .NET SDK | 11.0.100 kurulu; çalışma zamanları 9.0.20, 10.0.15, 11.0.0 |
| SQL Server | SQL Server 2025 Express (17.0.1000.7) – örnek: `.\SQLEXPRESS`, servis çalışıyor |
| LocalDB | Kurulu (`MSSQLLocalDB` otomatik örneği henüz oluşturulmamış) |
| sqlcmd | 17.0.1000.7 |
| Git | **PATH'te yok.** Yalnızca Visual Studio 18 Insiders ile gelen git 2.56.1 mevcut (aşağıya bakın) |
| Node.js | Kurulu değil (gerekli değil) |
| Docker | Kurulu değil (gerekli değil) |

### Bilinen ortam bağımlılıkları ve notlar

- **Git PATH'te değil:** Visual Studio'nun dahili Git'i şu konumdadır:
  `C:\Program Files\Microsoft Visual Studio\18\Insiders\Common7\IDE\CommonExtensions\Microsoft\TeamFoundation\Team Explorer\Git\cmd`
  Kalıcı çözüm için Git for Windows kurulması önerilir (`winget install --id Git.Git -e`).
- **OneDrive klasörü:** Proje şu an OneDrive ile eşitlenen *Masaüstü* altında. OneDrive; `.git`, `bin/`, `obj/` klasörlerinde dosya kilitleri ve eşitleme çakışmalarına yol açabilir. Proje OneDrive dışı bir klasöre (ör. `C:\dev\school-platform`) taşınmalıdır.
- **Tailwind CLI:** Windows'ta yalnızca x64 için hazır ikili dosya vardır.
- Geliştirme bağlantı dizesi `.\SQLEXPRESS` örneğini Windows kimlik doğrulamasıyla kullanır. Farklı bir SQL Server kullanıyorsanız bkz. [MSSQL yapılandırması](04-mssql-yapilandirma.md).
