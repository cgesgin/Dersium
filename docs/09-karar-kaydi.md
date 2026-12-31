# 9. Karar kaydı ve yol haritası

Çalışma oturumlarında alınan kararlar, gerekçeleri ve sıradaki işler. Yeni oturumlar en üste eklenir.

## 2026-12-24: yayına hazırlık

Kurulum adımları ve ayarlar: [Yayına alma](10-yayina-alma.md).

### Kararlar

| Konu | Karar | Gerekçe |
|---|---|---|
| Eksik ayar | Uygulama yayında başlamaz ve eksik ayarların adını yazar; değerlerini yazmaz | Eksik KVKK adresi veya SMTP ayarı kullanıcının önünde değil, kurulumda görünsün |
| Denetimin kapsamı | `Development` ve `Testing` dışındaki her ortam | `Prod` gibi yanlış yazılmış bir ad denetimi kapatmasın |
| `users …` komutları | Yalnızca bağlantı dizesi ve anahtar klasörü denetlenir | Başka anahtarla yazılan 2FA kurulumunu sunucu okuyamaz |
| Vekil sunucu başlıkları | Yalnızca ayarda adı geçen adreslerden; `X-Forwarded-Host` hiç kullanılmaz | Ziyaretçi IP adresini uydurup hız sınırını atlatamasın |
| `/health` | HTTPS'e yönlendirilmez | Yük dengeleyici ve kapsayıcı yoklamaları HTTP kullanır |
| SMTP | Mevcut `SmtpClient` kaldı; 465 ve 2465 kapıları başlangıçta reddedilir, iletiye `Message-ID` eklenir | Yeni paket gerekmedi; STARTTLS yeterli |
| E-posta sağlayıcısı | Resend, SMTP üzerinden. Yalnızca API anahtarı ve gönderen adresi dışarıdan verilir | Mevcut gönderici yeterli; yeni paket gerekmez |
| Gizli ayarlar | `.env` dosyası, paket eklemeden okunur; gerçek ortam değişkeni önceliklidir, testlerde hiç okunmaz | Anahtarların yazılacağı tek yer olsun; testler gerçek e-posta göndermesin |
| Yönetici 2FA'sı | Yalnızca `Development` ortamında zorunlu değil; yayında kapatılırsa uygulama başlamaz | Yerel denemede doğrulama uygulaması gerekmesin |
| SMTP denemesi | `email test --to <adres>` komutu | Sağlayıcı ayarı siteyi açmadan sınansın |

### Açık kalanlar

- Gerçek SMTP sağlayıcısı, alan adı ve sertifikayla deneme yapılmadı.
- KVKK, kullanım koşulları ve destek sayfalarının metinleri ve adresleri yok.
- Data Protection anahtarları diskte şifrelenmeden durur.

## 2026-12-24: hesap portalı (`/hesap`)

Kapsam [Faz 3 planında](07-faz3-analiz-ve-plan.md) kararlaştırılmıştı. Aşağıdakiler uygulama sırasında alınan kararlardır.

### Kararlar

| Konu | Karar | Gerekçe |
|---|---|---|
| Eski adresler | `/select-school` ve `/no-school` kaldırıldı, `/hesap`'a yönlendiriyor. Tek okullu kullanıcı yine doğrudan `/dashboard`'a gider | Yer imleri ve eski bağlantılar çalışmaya devam eder |
| Bildirim tercihi | Ayrı tablo yerine `auth.Users.SecurityAlerts` sütunu; ekranda yalnızca "Güvenlik uyarıları" var | Tek tercih için tablo gereksiz. "Dersium haberleri" gönderimi olmadığı için gösterilmedi |
| Doğrulanmamış e-posta | Davetler ve oturumsuz yapılmış başvurular yalnızca e-postası doğrulanmış hesaba listelenir | Adresi kanıtlamayan biri başkasının davetini göremez. E-postayla gelen şifre bağlantısını kullanmak adresi doğrular |
| Yanlış şifre ve kod | Hesap ekranındaki hatalı denemeler de giriş kilidine sayılır (5 deneme) | Açık kalmış bir oturumdan şifre veya kod denenemesin |
| Şifre değişimi | Diğer oturumlar kapanır, bekleyen sıfırlama bağlantıları geçersiz olur, bu cihaz açık kalır | |
| Oturum listesi | Yalnızca "Chrome, Windows" gibi bir etiket saklanır; API oturum kimliğinin kendisini değil özetini verir | Ham User-Agent ve IP oturumda tutulmaz, kimlik sızmaz |
| 2FA | Açmak şifre, kapatmak ve kod yenilemek geçerli kod ister. Açıkken kurulum yeniden başlatılamaz. Açılınca diğer oturumlar kapanır. Platform yöneticisi kapatamaz; henüz kurulmamışsa buradan da kuramaz, yalnızca komut satırından kurulur | Rolden önce açılmış bir oturumla yönetici doğrulaması kurulamasın |
| Uyarıları kapatmak | Kapatma işleminin kendisi her zaman e-postayla bildirilir | Ele geçirilmiş bir oturum uyarıları sessizce susturamasın |
| QR kod | Sunucuda `QRCoder` (MIT) ile üretilir, sayfada SVG olarak çizilir. Testte `ZXing.Net` ile geri okunur | Kendi QR kodlayıcımızı yazmamak; CSP gevşemez, anahtar bir resim adresine girmez |

### Tasarımla karşılaştırma

Artboard'lara sonradan erişildi ve ekranlar `Account*` artboard'larına göre yeniden düzenlendi: gruplu kenar menüsü, sekmeler, iki sütunlu genel bakış, başvuru adımları, sayfalama ve telefonda alt çubuk. Açık sekme adreste tutulur (`/hesap/guvenlik#oturumlar`). Bilinçli farklar:

| Tasarımda | Uygulamada | Neden |
|---|---|---|
| Birden çok e-posta ve telefon | Tek e-posta (salt okunur) ve tek telefon | [Faz 3 kararı](07-faz3-analiz-ve-plan.md) |
| Fotoğraf, dil seçimi, hesabı kapatma | Yok | Faz 3 kararı: sonraya bırakıldı |
| Beş bildirim seçeneği | Yalnızca "Güvenlik uyarıları" | Diğer seçeneklerin arkasında bir gönderim tercihi yok |
| "Kodları göster" | Yeni kurtarma kodu üretme | Kodlar yalnızca özet olarak saklanır |
| Oturumda şehir | Giriş tarihi | Konum bilgisi tutulmuyor |
| Düzenlenebilir kullanıcı adı | Salt okunur | Değiştirme işlevi yok |
| Başvuruda "Geri çekildi" | Yok | Geri çekme işlevi yok |
| Sayfalama her zaman görünür | Yalnızca 5 kayıttan fazlasında | Tek sayfada işlevsiz |

### Veritabanı

İki migration yalnızca sütun, indeks ve yabancı anahtar ekler: `AccountPortal` (`auth`) ve `AccountPortalApplications` (`schools`). İlki mevcut görünen adları son boşluktan ad ve soyada böler. Dolu veritabanında yükseltme `AccountMigrationTests` ile sınanır.

### Açık kalanlar

- E-postayı doğrulamak için ayrı bir ekran yok.
- QR kod gerçek bir telefon uygulamasıyla denenmedi.

## 2026-12-24: sistem testleri, git/CI ve yol haritası

### Kararlar

| Konu | Karar | Gerekçe |
|---|---|---|
| Sistem testleri | `tests/SchoolPlatform.Tests/EndToEnd/` altında; tarayıcı testleri gerçek uygulamaya karşı, geri kalanı HTTP ile | Başvuru → onay → davet zinciri daha önce tarayıcıda sonuna kadar koşturulmamıştı |
| Test tarayıcısı | Edge, yoksa Chrome; `DERSIUM_TEST_BROWSER` ile zorlanabilir | Linux geliştirme makinesinde ve CI'da Edge şartı kalksın |
| Test veritabanı | Gerçek SQL Server; bağlantı yalnızca `SCHOOLPLATFORM_TEST_SQLSERVER` ile verilir | Parola depoya, belgeye veya günlüğe girmez. `sa` yerine yalnızca test için yetkili bir hesap önerilir |
| CI | GitHub Actions; her PR'da ve `develop`/`main` push'unda Release derlemesi ve tüm testler | SQL Server parolası her çalıştırmada üretilir, depoda gizli bilgi tutulmaz |
| Dal akışı | Her iş `develop`'tan açılan bir `feature/` dalında, PR ile | Bkz. [Git iş akışı](05-git-is-akisi.md) |
| Sıradaki iş | Hesap portalı (`/hesap`) | Faz 3'ün kalan bölümü; kapsam kararları [Faz 3 planında](07-faz3-analiz-ve-plan.md) verildi |

### Bulunan ve düzeltilen hatalar

| Hata | Neden | Koruyan test |
|---|---|---|
| `/select-school` ve `/no-school`'da tema düğmesi kayboluyordu | Düğme, içeriği JS ile yazılan ad/e-posta alanının içindeydi | `AccountPortalUiTests` (sayfaların yerini `/hesap` aldı) |
| Okul paneli 390 px'de yatay taşıyordu | `.ds-table-wrap` konumlandırılmadığı için mutlak konumlu gizli başlıklar kaydırma alanından çıkıyordu | `AccountTests.Signed_in_pages_have_no_horizontal_overflow_on_a_phone` |
| Release derlemesi Linux'ta başarısızdı | Tailwind komutuna ters bölülü yol gidiyordu | CI'daki Release derlemesi |
| `Dark_is_the_default…` testi makinenin temasına bağlıydı | Chromium artık "tercih yok" durumunu bildirmiyor | Testin kendisi düzeltildi |

### Bilinen küçük sorun

Okul paneli yüklenirken "Çıkış"a basılırsa `/login` yerine `/login?expired=1` açılabiliyor ve "Oturumunuzun süresi doldu" mesajı görünüyor.

### Panel ve hesap tasarımının yenilenmesi

Kapsam: özellik eklenmez veya çıkarılmaz, mevcut ekranların tasarımı yenilenir. Ayrıntı ve kalan iş: [Kullanıcı deneyimi ve arayüz planı](11-arayuz-tasarim-plani.md).

| Konu | Karar | Gerekçe |
|---|---|---|
| Kabuk | Okul paneli, yönetici paneli ve hesap aynı başlık ve sol menüyü kullanır | Üç ayrı uygulama gibi görünüyordu |
| Okul paneli | Üç bölüm, açık olan adreste (`#kullanicilar`, `#davetler`, `#roller`) | Tek uzun sayfada işler birbirine karışıyordu; geri tuşu çalışır |
| Dar alanda tablo | Satırlar karta dönüşür | İşlem düğmeleri telefonda ekran dışında kalıyordu |
| Onaylar | Tarayıcının `confirm()` kutusu yerine `confirmAction()` | Sonucu ve eylemi açıkça yazabilmek |
| Giriş ekranı | "Davet bağlantımla hesap oluştur" düğmesi yerine açıklama satırı | Bağlantısı olmayan herkesi hata ekranına götürüyordu; davet zaten e-postadaki bağlantıyla açılır |
| Ana sayfa | "Neden" ve "Roller" tek bölüm, modüller ızgara, adımlar bağlı sıra | Sayfa uzun ve tekdüzeydi; metinler korunur |
| Hesap: iletişim ve genel bakış | Sekme yerine alt alta kartlar | Her sekmede tek ayar vardı; telefonda iki menü üst üste geliyordu |

Hesap, giriş ve tanıtım ekranları bu noktalarda artboard'lardan ayrılır.

### Okul panelinin kaldırılması (2026-12-31)

Önce hesap sistemi tamamlanacak; okul paneli (`/dashboard`) arayüzü bu nedenle kaldırıldı.

- Giriş, davet kabulü ve eski `/dashboard` adresi `/hesap`'a gider. "Okullarım" okulları ve görevleri gösterir, panele geçiş düğmesi yoktur.
- Okul yönetimi API'leri (`/api/school/*`: kullanıcı, davet, rol) ve testleri duruyor; panel yeniden yapılırken kullanılacak. O zamana kadar arayüzden davet gönderilemez.
- Yukarıdaki okul paneli kararları geçmiş kaydıdır.

### Tipografi ve düzen

Ayrıntı: [plan 12](12-tipografi-ve-duzen-plani.md).

- Başlıklar Schibsted Grotesk 600 (OFL, sunucudan), metinler Inter. Yazı boyutları yalnızca `app.css` içindeki dokuz `--t-*` değişkeninden gelir; en küçüğü 13 px. Bunu `Text_uses_only_the_type_scale` testi denetler.
- Hesap sayfalarında sekme yok: bölümler alt alta, eski `#oturumlar` gibi bağlantılar bölüme gider. Telefonda menü tek satırdır.
- Henüz kullanılamayan modüller sitede "Hazırlanıyor" başlığı altındadır; ekranı olmayan rol ve davet yönetimi de buna dahildir. Bir modül açılınca `home.html` ve `features.html` içinde yeri değiştirilmelidir.

### Hata ve yasal sayfalar (2026-12-31)

Ayrıntı: [plan 13](13-eksik-sayfalar-plani.md).

- Tarayıcı isteklerinde hatalar tasarımlı sayfayla, gerçek durum koduyla gösterilir (`ErrorPages`); API'ler JSON almaya devam eder. 502 ve 503'ü nginx gösterir (`deploy/nginx`).
- Yetkisiz kişi `/admin`'de yönlendirilmez, 403 sayfasını görür.
- Yasal metinler dış adres yerine sitenin içindedir. Taslak işareti kaldıkça uygulama yayında başlamaz.
- Formlarda "okudum ve kabul ediyorum" yerine "okudum" yazar: aydınlatma, açık rıza değildir. Hukukçu onayı bekliyor.

### Yol haritası

1. ~~Git ve CI~~
2. ~~Hesap portalı (`/hesap`)~~
3. ~~Yayına hazırlık~~ (kod tarafı; dışarıdan gelecek bilgiler yukarıda)
4. ~~Arayüz yenileme~~ (açık kalanlar: [plan 11.0](11-arayuz-tasarim-plani.md))
5. **Belgeler:** mimari ve kimlik doğrulama belgelerinin Faz 2 ve 3'e göre güncellenmesi.
6. **Okul modülleri:** sınıf/şube ve öğrenci kaydı; ardından ders programı, yoklama, not, duyuru. Özellikler sayfası bunların bir bölümünü şimdiden anlatıyor.
