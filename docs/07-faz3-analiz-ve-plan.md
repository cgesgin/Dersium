# Faz 3 — Analiz ve uygulama planı (Faz A)

Tarih: 2026-12-19. Dal: `feature/public-site-account-portal` (`develop`'tan açıldı).

Bu belge; tanıtım sitesi, yenilenen giriş ekranları ve hesap portalı işine başlamadan önce yapılan incelemenin sonucudur. Uygulama ilerledikçe güncellenir.

## 1. Başlangıç durumu (doğrulandı)

| Kontrol | Sonuç |
|---|---|
| Dal | `develop` temiz; tek commit `e5d2365`. Yeni dal: `feature/public-site-account-portal`. Remote yok. |
| Test veritabanı | Bu makinede `.\SQLEXPRESS` yok. **LocalDB** (`(localdb)\MSSQLLocalDB`) kullanılıyor: `SCHOOLPLATFORM_TEST_SQLSERVER="Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True"` |
| Mevcut testler | `dotnet test --solution SchoolPlatform.slnx -c Release` → **94 / 94 geçti** (LocalDB, 2026-12-19). |
| Tasarım kaynağı | Claude Design artifact'ı okunabildi. 65 artboard'un 56'sı bu işle ilgili; hepsi satır içi stilli HTML olarak indirildi (ölçüler doğrudan okunabiliyor). |

## 2. Tasarım envanteri

Tüm artboard'lar aynı değişken setini kullanıyor (`--bg`, `--surf`, `--surf2`, `--text`, `--soft`, `--muted`, `--dim`, `--line`, `--line2`, `--field`, `--field-b`, `--btn`, `--btn-text`, `--nav`, `--hover`, `--ok`) ve ek olarak `--dot` (noktalı arka plan) ile `--shadow` tanımlıyor. Görev metnindeki tabloyla birebir aynı; bu iki ek değişken de merkezi tema dosyasına alınacak. Tema düğmesi tek düğme: koyu temadayken "Açık tema", açık temadayken "Koyu tema" yazıyor.

Yazı tipi Inter (400–700). Başlıklar 600/510 ağırlık, `letter-spacing` −0.03em civarı; gövde metni −0.011em. Mobil kırılım 900px (panel gizlenir, form tam genişlik).

| Grup | Artboard (masaüstü / mobil / açık tema) | Hedef adres |
|---|---|---|
| Site | Home / HomeMobile / HomeLight, HomeMobileLight | `/` |
| Site | Features / FeaturesMobile / FeaturesLight | `/ozellikler` |
| Site | Contact / ContactMobile / ContactLight | `/iletisim` |
| Site | MenuMobile | Tüm site sayfalarında tam ekran menü |
| Giriş | Main / MainMobile / MainLight, MainMobileLight | `/login` |
| Giriş | TwoFactor / TwoFactorMobile | `/two-factor` |
| Giriş | ForgotPassword, ForgotPasswordSent (+ mobil) | `/forgot-password` (iki durum tek sayfa) |
| Başvuru | Register, RegisterAddress, RegisterContact, RegisterReview, RegisterDone (+ mobil, Register açık tema) | `/apply` (adımlar tek sayfa) |
| Davet | Invite, InvitePassword (+ mobil) | `/invite` |
| Hesap | AccountHome (+ mobil, açık tema), AccountHomeEmpty (+ mobil) | `/hesap` |
| Hesap | AccountSchools, AccountApplications, AccountProfile, AccountSecurity, AccountContact (+ mobil) | `/hesap/okullar`, `/hesap/basvurular`, `/hesap/profil`, `/hesap/guvenlik`, `/hesap/iletisim` |

Kapsam dışı bırakılan artboard'lar: `SchoolSelect*`, `NoMembership*` (görev gereği hesap portalı bunların yerini alır).

Tasarımı olmayan mevcut sayfalar: `/reset-password` (yeni şifre belirleme), `/dashboard` (okul paneli), `/admin` (platform yönetimi). `/reset-password` giriş ekranlarının ortak düzeniyle yeniden giydirilecek. `/dashboard` ve `/admin` işlev olarak korunacak; yeni tasarım sistemine geçirilmeleri ayrı bir iş olarak not edildi (bkz. riskler).

## 3. Mevcut yapının yeniden kullanımı

| İhtiyaç | Mevcut karşılığı | Yapılacak |
|---|---|---|
| Giriş, kilitleme, hız sınırı | `LoginService`, `/api/auth/login`, `LoginRateLimitPolicy` | Değişmez; yalnızca yeni ekran bağlanır. |
| 2FA | `TwoFactorService`, `LoginChallenge`, `/api/auth/two-factor` | Değişmez; yeni ekran (6 kutulu kod girişi). |
| Şifre sıfırlama | `PasswordResetService` (e-posta **veya kullanıcı adı** kabul ediyor, bekleme süresi 60 sn) | Değişmez; "Yeniden gönder (0:45)" sayacı mevcut bekleme süresine bağlanır. |
| Başvuru | `ApplicationForm`/`ApplicationValidator` 4 adım, alanlar tasarımla birebir aynı; `SubmissionKey` ile tekrar gönderim koruması | Değişmez; yeni ekranlar. İl/ilçe: mevcut `turkiye-il-ilce.json`. |
| Davet | `InvitationService` (yeni hesap + mevcut hesap yolları, atomik kabul) | Hesap portalından **kabul/ret** için iki yeni işlem (aşağıda). |
| Giriş sonrası yönlendirme | `PostLoginNavigator`: 1 okul → `/dashboard`, çok okul → `/select-school`, okul yok → `/no-school` | Çok okul ve okul yok durumları `/hesap`'a gider; eski adresler `/hesap`'a yönlendirir. Platform yöneticisi davranışı korunur. |
| CSRF | `RequireAntiforgeryToken()` uç nokta bazında | Tüm yeni POST/PUT/DELETE uç noktalarına eklenir; **tüm uç noktaları tarayıp CSRF'siz değiştirici uç nokta bırakmayan** bir test eklenir. |
| Hız sınırı | `PublicFormRateLimitPolicy` (IP başına) | İletişim formu da bu politikayı kullanır. |
| CSP | `script-src 'self'; style-src 'self'; font-src 'self'` | Gevşetilmez. Satır içi script/stil yok; Inter kendi sunucumuzdan; tema başlatma için `<head>` içinde senkron yüklenen küçük bir dosya (`/js/theme-init.js`). |

## 4. Eksik işlevler ve veritabanı değişiklikleri

Modül kuralı korunur: her modül kendi şemasına yazar, başka modülün tablosuna doğrudan erişmez.

| Değişiklik | Modül / şema | Not |
|---|---|---|
| `ContactMessage` tablosu (ad, e-posta, okul, telefon, konu, mesaj, KVKK onay zamanı, gönderim anahtarı) | Yeni küçük modül `Site`, şema `site` | Tekrar gönderim: istemcinin ürettiği `SubmissionKey` benzersiz indeksle; ayrıca aynı e-posta + aynı mesaj kısa sürede ikinci kez gelirse yeni kayıt açılmaz. |
| İletişim bilgileri ayarı `Site:Contact:{Email,Phone,Address,Hours}` | `appsettings` | Sunucu tarafında sayfaya yazılır (Faz C’de ayrı bir API yerine; bkz. docs/08-tanitim-sitesi.md); boş değer ekranda hiç gösterilmez. |
| `ApplicationUser`: `GivenName`, `FamilyName`, `Title` (unvan) | `auth` | Mevcut `DisplayName` korunur ve bu iki alandan güncellenir; migration mevcut `DisplayName`'i son boşluktan bölerek doldurur (veri kaybı yok). |
| `UserSession`: `DeviceLabel` (ör. "Chrome, Windows") | `auth` | Ham User-Agent veya IP saklanmaz. Konum (şehir) bilgisi **gösterilmez**: altyapı yok, uydurulmaz. |
| Şifre değiştirme, oturum listeleme/kapatma, kurtarma kodlarını yenileme uç noktaları | `auth` | Mevcut `UserManager`, `SessionManager`, `TwoFactorService` kullanılır. Kurtarma kodları hash'li saklandığı için "göster" değil "yeni kod üret" yapılır. |
| `InvitationStatus.Declined` | `schools` | Alıcı hesaptan reddedebilir. Sayısal enum; şema değişmez, migration gerekmez. |
| "Bekleyen davetlerim" ve "Başvurularım" sorguları | `schools` | Yalnızca oturumdaki kullanıcının **doğrulanmış** e-postasıyla eşleşir; okul filtresi atlanan sorgu dar tutulur (tek kullanıcı). |
| `SchoolApplication.SubmittedByUserId` (boş olabilir) | `schools` | Girişli kullanıcı başvururken dolar; eski kayıtlar e-posta eşleşmesiyle bulunur. |
| Bildirim tercihleri tablosu | `auth` | Kapsam kararı bekliyor (bkz. bölüm 6). |

Tüm migration'lar yalnızca sütun/tablo ekler; mevcut tablo silinmez. Boş veritabanında kurulum ve mevcut şemadan yükseltme ayrı ayrı denenecek.

## 5. Uygulama sırası

Görevdeki fazlar izlenir; her faz doğrulandıktan sonra commit edilir.

- **B — Tasarım temeli:** Inter (OFL, `wwwroot/fonts`), tema değişkenleri, `theme-init.js` (ilk boyamadan önce `data-theme`), tema düğmesi, düğme/form/kart/bölüm başlığı bileşenleri. Plus Jakarta ve eski `ds-*` bileşenleri, `/dashboard` ve `/admin` kırılmasın diye geçiş tamamlanana kadar korunur.
- **C — Site:** gezinme + mobil menü, ana sayfa, özellikler, iletişim (+ uç nokta, tablo, testler), alt bilgi.
- **D — Giriş ekranları:** giriş, 2FA, şifremi unuttum, başvuru adımları, davet. Yönlendirme değişikliği ve eski adreslerin yönlendirilmesi.
- **E — Hesap portalı:** genel bakış/boş durum, okullarım (davet kabul/ret), başvurularım, profil, güvenlik, iletişim ve bildirimler.
- **F — Bütünleştirme:** migration doğrulaması, tüm testler, tarayıcı testleri (1440 / 1024 / 768 / 390 px), erişilebilirlik ve güvenlik incelemesi, Release derlemesi, belgeler.

## 6. Kullanıcı kararı gereken konular

Tasarımda olup arka uçta karşılığı olmayan öğeler. Görev "desteklenmeyen özellik uydurma" diyor; bunlar ya güvenli biçimde arka uçla birlikte yapılmalı ya da ekrandan çıkarılmalı:

1. **İletişim ve bildirimler:** tasarım birden çok e-posta (doğrulama, birincil yapma) ve birden çok telefon gösteriyor; sistemde kullanıcı başına tek e-posta var. Birincil e-postayı değiştirmek giriş kimliğini değiştirir (güvenlik açısından hassas). Bildirim seçeneklerinden "Güvenlik uyarıları" ve "Dersium haberleri" için şu an gönderim yok.
2. **Profil:** fotoğraf yükleme, dil seçimi (İngilizce çeviri yok), hesabı kapatma.
3. **Güvenlik:** iki aşamalı doğrulama şu an yalnızca platform yöneticileri için ve yalnızca komut satırından kuruluyor. Diğer kullanıcılara hesaptan açma/kapatma verilecek mi? (Yöneticiler için kapatma hiçbir durumda verilmez.)
4. **Tarayıcı testleri:** depoda tarayıcı testi altyapısı yok. Öneri: yalnızca test projesine `Microsoft.Playwright` eklemek ve kurulu Edge'i kullanmak.
5. **Alt bilgi bağlantıları:** "Hakkımızda" ve "Çerez Politikası" için içerik ya da adres yok. Varsayılan: KVKK/Koşullar/Destek gibi yapılandırmadan okunur; adresi tanımlanmamış bağlantı gösterilmez.

### Verilen kararlar (2026-12-19)

| Konu | Karar |
|---|---|
| İletişim ve bildirimler | Tek e-posta (giriş adresi, salt okunur) + tek telefon + bildirim tercihleri. Ek adres/telefon listesi ekranda yer almaz. |
| Profil ek özellikleri | Fotoğraf yükleme, hesabı kapatma ve dil seçimi **sonraya bırakıldı**; bu fazda ekranda gösterilmez (baş harfli daire kalır). |
| İki aşamalı doğrulama | Tüm kullanıcılar hesaptan isteğe bağlı açabilir (kurulum anahtarı + QR), geçerli kodla kapatabilir. Platform yöneticileri için zorunlu kalır, kapatılamaz. |
| Tarayıcı testleri | Yalnızca test projesine `Microsoft.Playwright`; kurulu Edge kullanılır. |

## 7. Riskler

- **Görsel tutarlılık:** `/dashboard` ve `/admin` tasarımda yok; eski görünümde kalırsa giriş sonrası okul paneline geçişte stil değişir.
- **Ana sayfa önizlemesi:** "Örnek görünüm" kartı ve "Okullarınız" listesi tasarımda sabit örnek veridir. Herkese açık sayfada gerçek okul/kullanıcı verisi gösterilmez; örnek içerik "Örnek görünüm" etiketiyle tasarımdaki gibi kalır.
- **Pazarlama metni:** Özellikler sayfası henüz yapılmamış modülleri (yoklama, not, ders programı) anlatıyor. Görev metni değiştirmeyi yasaklıyor; ürün tarafında bilinçli bir karar olarak not edildi.
- **Hesap kapatma:** bir okulun son ana yöneticisi hesabını kapatırsa okul sahipsiz kalır; yapılacaksa bu durum engellenmeli.
- **Kapsam:** iş çok büyük; her faz ayrı commit ve ayrı test turu ile ilerleyecek.
