# Test raporu: kimlik doğrulama, okul başvurusu ve yetkilendirme

Tarih: 2026-12-18. Dal: `feature/authentication` (commit edilmedi; `main`/`develop` değişmedi, remote yok).

Eksik kalan testler: [test-eksikler.md](test-eksikler.md).

## 1. Derleme

| Yapılandırma | Sonuç |
|---|---|
| Debug | 0 uyarı, 0 hata |
| Release (`TreatWarningsAsErrors`) | 0 uyarı, 0 hata |
| Tailwind CSS | Derleme sırasında üretildi (`ds-*` bileşenleri çıktıda var) |

## 2. Otomatik testler (xUnit, gerçek SQL Server)

Komut: `dotnet test --solution SchoolPlatform.slnx -c Release`

**Sonuç: 94 test, 94 geçti, 0 başarısız, 0 atlandı.** Son çalıştırma Release'te yapıldı. Aynı test kümesi daha önce Debug'da da çalıştırıldı ve bir test düzeltildikten sonra tamamı geçti.

Her çalıştırma geçici bir `SchoolPlatform_Test_<guid>` veritabanı oluşturur ve sonunda siler. Geliştirme veritabanına dokunmaz.

| Sınıf | Kapsam |
|---|---|
| `Authentication/LoginTests` (Faz 1, güncellendi) | E-posta/kullanıcı adıyla giriş, hatalı parola, pasif hesap, kilitli hesap ve geçici kilitlenme, "beni hatırla", çıkış, oturum durumu, CSRF. Girişten sonra okulsuz kullanıcı artık `/no-school`'a gider. |
| `Authentication/PageAccessTests` (güncellendi) | Oturumsuz panel erişimi; aktif okul yoksa `/dashboard` → `/select-school`; açık yönlendirme koruması |
| `Authentication/PasswordResetTests` (yeni) | Mevcut hesaba bağlantı gitmesi ve yeni parola; eski oturumların düşmesi; bilinmeyen e-posta için aynı yanıt ve e-posta gönderilmemesi; kullanılmış, süresi dolmuş ve geçersiz belirteç; zayıf parola ve eşleşmeyen parola; e-posta teslim hatasında genel yanıt + güvenlik kaydı |
| `Schools/LoginFlowTests` (yeni) | 1 üyelik → `/dashboard`; birden çok üyelik → `/select-school`; üyelik yok → `/no-school`; askıdaki üyelik seçilemez; platform yöneticisi için TOTP zorunlu ve tamamlanmamış 2FA'nın oturum vermemesi; yanlış kod; kodun tekrar kullanılamaması; kurtarma kodunun tek kullanımlık olması; doğrulayıcısı kurulmamış yöneticinin giriş yapamaması; okul rolünün platform yetkisi vermemesi |
| `Schools/TenancyTests` (yeni) | Üye olunmayan okulu seçme reddi; okul değiştirirken üyeliğin yeniden doğrulanması; askıya alınan üyeliğin bir sonraki istekte erişimi kaybetmesi; global sorgu filtreleri (okul yoksa hiç kayıt dönmemesi, toplu güncellemenin de filtrelenmesi); başka okula yazma girişiminde `TenantViolationException`; `OkulId`'nin sunucuda atanması; başka okulun kaynaklarına kimlikle erişilememesi (404) |
| `Schools/ApplicationTests` (yeni) | 4 adımın sunucu doğrulaması (il/ilçe uyumu dahil); gönderimin kalıcı kayıt oluşturması ve tekrar gönderimde aynı numarayı vermesi; aynı kurum kodu ve açık rıza eksikliği reddi; durum geçmişi (alındı → inceleniyor → onaylandı → aktif); onayla okul, varsayılan roller, ayarlar, sahip hesabı ve üyeliğin oluşması; etkinleştirme bağlantısıyla sahibin girişi; mevcut hesabın tekrar oluşturulmaması; reddin kaydedilmesi ve kurum kodunun serbest kalması; yönetici API'sinin 2FA'lı platform yöneticisi gerektirmesi; 81 il / 973 ilçe listesi |
| `Schools/InvitationTests` (yeni) | Yeni kullanıcının daveti kabul edip davet edilen rolle katılması; davetin tekrar kullanılamaması; mevcut kullanıcının yeni hesap açmadan okula eklenmesi (eski üyelikleri korunarak); başka e-postayla kabul reddi; süresi dolmuş ve iptal edilmiş davetler; geçersiz belirteç; üyeye ve bekleyen davete tekrar davet engeli; yetkisiz kullanıcının davet gönderememesi; yöneticinin "Ana yönetici" rolünü dağıtamaması; e-posta hatasında davetin iptali |
| `Schools/AuthorizationTests` (yeni) | Sahibin rol oluşturması/güncellemesi ve izinlerin anında etkili olması; kimsenin sahip olmadığı izni verememesi; sahip rolünün kilitli olması; son sahibin korunması; kullanımdaki rolün silinememesi; yetkisiz üye işlemlerinin reddi; askıya alınan üyenin okula erişimini kaybetmesi |
| Faz 0 sağlık testleri | `/health/live`, `/health/ready` |

Test yazarken bulunup düzeltilen hata: başvuru numarası üretiminde SQL `NEXT VALUE FOR` alt sorguya sarıldığı için her başvuru 500 hatası veriyordu. Sorgu düzeltildi (`ApplicationService.cs`).

## 3. Uçtan uca tarayıcı testi (headless Edge, kısmi)

Ayrı bir geçici veritabanında (`SchoolPlatform_E2E_*`) ve ayrı portta (5099) çalıştırıldı. Hesaplar gerçek CLI komutlarıyla oluşturuldu (`users create`, `users grant-platform-admin`, `users totp-setup`).

İlk tam turda **43 kontrol geçti**:
- **Giriş ekranı:** masaüstünde bilgi paneli görünüyor; Plus Jakarta Sans yükleniyor; tüm alanların etiketi var; girdi yüksekliği 48–50 px; köşe yarıçapı 10 px; boş gönderimde alan hatası ve `aria-invalid`; odak halkası görünür.
- **Şifremi unuttum:** gönderildi ekranı ve maskeli e-posta; e-postanın gerçekten teslim edilmesi; belirtecin adres çubuğundan silinmesi; yeni parolayla `/login?reset=1`; kullanılmış bağlantıda geçersiz uyarısı.
- **Okul başvurusu:** 4 adım, her adımda doğrulama; il seçilince ilçe listesinin dolması; "Adım 2 / 4 · Adres" göstergesi; özetin gerçek verilerle dolması; "Düzenle"nin doğru adıma dönmesi ve değerleri koruması; sayfa yenilenince taslağın korunması; onay kutusunun zorunlu olması; gerçek `BSV-YYYY-NNNNNN` numarası; gönderimden sonra taslağın silinmesi; localStorage'ın boş kalması.
- **2FA:** doğrulamadan önce oturum çerezi oluşmuyor; yanlış kodda hata mesajı görünüyor.
- **Mobil (390 px):** giriş, şifremi unuttum, başvuru ve okul yok ekranlarında panel gizli ve yatay taşma yok; adım metni görünür; form tam genişlikte.
- Tarayıcıda **0** JS/konsol hatası.

Bu turda bulunan ve düzeltilen hata: başvuru özetinde telefon ham haliyle (`05321234567`) gösteriliyordu. Artık sunucunun kaydettiği biçimde (`0532 123 45 67`) gösteriliyor (`apply.js`).

**Tamamlanamayanlar:**
- İlk turda CLI ile oluşturulan test hesaplarının parolası, test betiğinin stdin'e eklediği BOM nedeniyle yanlış kaydedildi. Bu bir **test betiği** hatasıydı, uygulama hatası değil. Bu yüzden giriş gerektiren adımlar (okulsuz giriş, yönetici 2FA'sı, onay, davet) o turda başarısız göründü.
- Betik düzeltildikten sonraki ikinci tur yönetici onay adımına kadar ilerledi (2FA → okul seçiminde "Yönetici Paneli" → yönetici paneli → başvuru detayı). Ancak "Onayla" düğmesinin açtığı `confirm()` penceresinde headless tarayıcı takıldı.
- Kullanıcının isteğiyle test aşaması burada kapatıldı. Onay → sahip hesabını etkinleştirme → davet → yeni üye zinciri tarayıcıda **sonuna kadar koşturulmadı**. Aynı zincir API düzeyinde otomatik testlerle doğrulandı (bölüm 2).

Ekran görüntüleri (geçici): `C:\Users\domates\AppData\Local\Temp\claude\s\096097631254\scratchpad\e2e\shots\`

## 4. Geliştirme sunucusu

Uygulama `scripts/run.ps1` ile geliştirme veritabanına (`SchoolPlatform_Dev`) bağlı olarak **http://localhost:5041** adresinde çalışıyor:

| Uç nokta | Durum |
|---|---|
| `/health/live` | 200 |
| `/health/ready` | 200 |
| `/login` | 200 |
| `/apply` | 200 |
| `/forgot-password` | 200 |
| `/api/applications/locations` | 200 |

Platform yöneticisi oluşturmak için (parola ve doğrulama kodu terminalde sorulur):

```powershell
dotnet run --project src/SchoolPlatform --no-build -- users create --username admin --email admin@ornek.com
dotnet run --project src/SchoolPlatform --no-build -- users grant-platform-admin --user admin
dotnet run --project src/SchoolPlatform --no-build -- users totp-setup --user admin
```

Geliştirmede e-postalar `src/SchoolPlatform/App_Data/mail/` klasörüne `.eml` dosyası olarak yazılır.

## 5. Temizlik notu

Doğrulama sırasında SQL Express'te `SchoolPlatform_E2E_*` adlı **geçici test veritabanları** oluşturuldu. Bunlar yalnızca test verisi içerir, geliştirme veritabanıyla ilgisi yoktur ve silinmeleri güvenlidir. Kullanıcı onayı olmadan silinmediler. Oluşturulan 9 veritabanı: `SchoolPlatform_E2E_12181456`, `_12181457`, `_12181458`, `_12181458b`, `_12181459`, `_12181500c`, `_12181501d`, `_12181507e`, `_12181525f`.
