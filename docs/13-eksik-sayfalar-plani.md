# 13. Eksik sayfalar ve arayüzün tamamlanması

> **Durum:** 13.2 (hata sayfaları), 13.3 (yasal sayfalar) ve 13.4 içindeki 10. madde uygulandı; 13.4'ün kalanı bekliyor. **Tarih:** 2026-12-31.

Amaç: hesap sistemi ve tanıtım sitesinde yarım, boş veya çıkmaz ekran bırakmamak. Okul modülleri (öğrenci, ders, yoklama, not) ve okul paneli kapsam dışıdır.

## 13.1 Bugünkü durum

Çalışan uygulamada denendi.

| Durum | Kullanıcının gördüğü |
|---|---|
| Yanlış adres | Düz sistem metni: "Status Code: 404; Not Found" |
| `/kvkk`, `/kosullar`, `/destek` | Ham JSON; altı ekrandan bağlantı veriliyor |
| Yetkisiz kişi `/admin` açarsa | Açıklama olmadan `/hesap`'a gider |
| Sunucu hatası (yayında) | Sistem yanıtı; tasarımlı sayfa yok |
| Uygulama kapalıyken (502) | Vekil sunucunun İngilizce sayfası |
| Site simgesi, `robots.txt` | Yok |

## 13.2 Hata sayfaları

Hepsinde aynı düzen, sayfanın ortasında: arka planda büyük hata kodu, önde başlık, açıklama, **Geri dön** ve duruma göre asıl düğme. Altında o hataya özel bir kart bulunur: 403 ve 404'te gidilecek yerler, 429'da kalan süre, 500'de kopyalanabilir hata kodu, 502 ve 503'te sıradaki otomatik deneme. İki tema, telefon ve klavye desteklenir.

Geri dön önceki sayfayı açar; önceki sayfa yoksa ana sayfaya gider.

| Kod | Başlık | Açıklama | Düğmeler |
|---|---|---|---|
| 400, 405 | Bu istek tamamlanamadı | Sayfayı yenileyip yeniden deneyin. | Geri dön · Ana sayfaya git |
| 403 | Bu sayfayı açma yetkiniz yok | Yetkiniz olduğunu düşünüyorsanız okul yönetiminize başvurun. | Geri dön · Hesabıma git |
| 404 | Bu sayfa bulunamadı | Adres değişmiş veya yanlış yazılmış olabilir. | Geri dön · Ana sayfaya git |
| 429 | Çok fazla deneme yapıldı | Biraz bekleyip yeniden deneyin. | Geri dön · Yeniden dene |
| 500 | Bir şeyler ters gitti | Sorun bizden kaynaklanıyor. Sürerse aşağıdaki kodu bize iletin. | Geri dön · Yeniden dene |
| 502, 503, 504 | Dersium'a şu anda ulaşılamıyor | Sayfa kendiliğinden yeniden denenir. 503'te başlık: Kısa bir bakımdayız. | Geri dön · Şimdi dene |

Kurallar:

- **Durum kodu korunur.** 404 sayfası 404 döner, 200 değil; arama motoruna kapalıdır.
- **API değişmez.** `/api/*` JSON döndürmeye devam eder, ayrım `Accept: text/html` ve yola göre yapılır. Eksik `.css`, `.js` gibi dosyalar HTML döndürmez.
- **401 için sayfa yok:** kullanıcı bugünkü gibi girişe, oradan kaldığı sayfaya gider.
- **500** teknik ayrıntı göstermez; yalnızca günlükte aranabilen bir hata kodu yazar. Sayfa veritabanına ihtiyaç duymaz.
- **502, 503, 504 uygulamadan gelemez**, çünkü o sırada uygulama kapalıdır. Tek dosyalık, dışarıdan hiçbir şey istemeyen bir sayfa hazırlanır ve nginx'e tanıtılır (`error_page`); ayarı [10. belgeye](10-yayina-alma.md) eklenir.
- **`/admin`:** yetkisiz kişi 403 sayfasını görür. Platform yöneticisi olup ikinci doğrulamayı yapmamış kişiye bunun nedeni yazılır.

Ekran içi hatalar da aynı dile gelir: bağlantı kopması, oturumun bitmesi (girişe yönlendirip geri getirme) ve listenin yüklenememesi (yerinde "Yeniden dene").

## 13.3 Yasal sayfalar ve destek

Dört sayfa sitenin içinde, ortak bir okuma düzeniyle: ortalı başlık alanı, Geri dön ve Yazdır, "Kısaca" özeti, içindekiler ve uzun metin. KVKK metninin 14 bölümlük tam taslağı önizlemededir; diğerleri aynı ayrıntıda yazılacaktır.

| Adres | İçerik |
|---|---|
| `/kvkk` | Veri sorumlusu, işlenen veriler, amaç ve hukuki sebep, aktarım, saklama, haklar ve başvuru yolu |
| `/kosullar` | Hizmetin kapsamı, hesap ve okul sorumlulukları, kabul edilebilir kullanım, askıya alma, sorumluluk, değişiklikler |
| `/cerez` | Aşağıdaki çerez ve tarayıcı kaydı listesi |
| `/destek` | Giriş, davet, şifre ve başvuru sorunlarının kısa çözümleri; sonunda iletişim formu |

**Metinleri kodun gerçekte yaptığına göre taslak olarak yazarım; hukuki onay yerine geçmez.** Yayından önce hukukçu onayı gerekir. Taslakta kullanılacak gerçekler:

| Konu | Uygulamadaki durum |
|---|---|
| Başvuru | Okul bilgileri, yetkilinin adı, unvanı, e-postası, telefonu |
| İletişim formu | Ad, e-posta, isteğe bağlı okul ve telefon, mesaj |
| Hesap | Ad, kullanıcı adı, e-posta, isteğe bağlı telefon ve unvan, okul ve rol |
| Güvenlik kaydı | IP adresi ve tarayıcı bilgisi; varsayılan 365 gün sonra silinir |
| Çerezler | Oturum, form güvenliği (CSRF), iki aşamalı doğrulama. Hepsi zorunlu; izleme veya reklam çerezi yok |
| Tarayıcı kaydı | Tema tercihi; sekme açıkken başvuru taslağı |

Hukukçuya sorulacaklar:

1. **Onay cümlesi.** Formlarda "KVKK Aydınlatma Metni'ni okudum ve **kabul ediyorum**" yazıyor. Aydınlatma bilgilendirmedir ve açık rızayla aynı kutuda birleştirilmemesi beklenir. Önerim: "okudum". Davet ekranında koşulların kabulü ayrı kalır.
2. **Roller.** Okul verisinde veri sorumlusunun okul, Dersium'un veri işleyen olup olmadığı.
3. **Saklama.** Başvuru ve iletişim mesajları için süre ve silme işi bugün yok.
4. **Öğrenci verisi.** Öğrenci modülü açılmadan metin yeniden gözden geçirilmeli.

Yalnızca zorunlu çerez kullanıldığı için çerez onay penceresi önermiyorum; bu da hukukçuya doğrulatılmalı.

**Yarım metin yayına çıkmaz:** boş şirket bilgisi veya "taslak" işareti kaldığı sürece uygulama yayında başlamaz. Dış adres isteyen `App:KvkkUrl`, `TermsUrl`, `CookiePolicyUrl` ve `SupportUrl` ayarları kalkar.

## 13.4 Diğer eksikler

| No | Ekran | Yapılacak | Sunucu işi |
|---|---|---|---|
| 1 | İlk şifre | Yeni müdüre "Hesabınızı kurun" metni, kullanıcı adı görünür; kaydedince girişte e-posta hazır gelir | Az |
| 2 | Başvuru bitti | Numara belirgin ve kopyalanabilir; sonucun nereye geleceği; ana sayfaya çıkış | Yok |
| 3 | Davet geçersiz | Kimden yeni davet isteneceği. Alt bilgideki çıkmaz "Davetle katıl" kalkar | Yok |
| 4 | İki aşamalı doğrulama | Kurulum anahtarı ve kurtarma kodları için "Kopyala" ve "İndir" | Yok |
| 5 | E-posta doğrulanmadı | "Doğrulama e-postası gönder" düğmesi ve sonuç ekranı | Var |
| 6 | Yönetici paneli | Bekleyen sayısı, arama, karardan sonra sıradaki başvuru | Var |
| 7 | İletişim mesajları | Mesajlar kaydediliyor ama okunacak ekran yok; yönetici paneline "Mesajlar" | Var |
| 8 | E-postalar | Düğmeli sade HTML sürüm, bağlantı süresi | Var |
| 9 | Site bilgileri | Simge, paylaşım görseli ve başlıkları, `robots.txt`, site haritası | Az |
| 10 | Eşzamanlı istek hataları | Aynı anda iki giriş veya aynı başvuru sunucu hatası/yanlış uyarı veriyor | Var |

E-posta adresi değiştirme, profil fotoğrafı, dil seçimi ve hesap kapatma önceki kararlar gereği kapsam dışı. Davet gönderme ve rol yönetimi okul paneliyle birlikte gelecek.

## 13.5 Uygulama sırası

| Aşama | İçerik | Bittiğinde |
|---|---|---|
| **1. Hata sayfaları** | 13.2 ve 13.4 no 10 | Hiçbir adres ham metin göstermez |
| **2. Yasal sayfalar ve destek** | 13.3; bütün alt bilgi ve onay bağlantıları | Ölü bağlantı kalmaz |
| **3. Hesap akışları** | 13.4 no 1–5 | Müdür ve davetli yolda kalmaz |
| **4. Yönetim ve e-posta** | 13.4 no 6–8 | Başvuru ve mesajlar tek yerden yönetilir |
| **5. Site bilgileri ve son denetim** | 13.4 no 9; bütün ekranlar | 13.6 sağlanır |

## 13.6 Bitti sayılması için

- Sitedeki bütün iç bağlantılar otomatik testte gezilir; hiçbiri 404 vermez.
- 400, 403, 404, 429 ve 500 testte üretilir: doğru durum kodu, tasarımlı sayfa; API'de JSON.
- 502 sayfası ağ kapalıyken tek dosya olarak açılır. Gerçek nginx denemesi kurulumda yapılır.
- Bütün sayfalar 390, 768, 1024 ve 1440 px'te, iki temada taşmaz; yazılar [12. belgedeki](12-tipografi-ve-duzen-plani.md) ölçektedir.
- Yer tutucu kalan yasal metinle yayın denetimi başarısız olur.

## 13.7 Karar bekleyenler

| No | Karar | Öneri |
|---|---|---|
| 1 | Yasal metinler sitenin içinde mi, dış adreste mi? | Sitenin içinde |
| 2 | Kapsam beş aşamanın tamamı mı? | Evet, bu sırayla |
| 3 | Şirket unvanı, adresi, KVKK başvuru e-postası | Sizden gelecek; gelene kadar `[Şirket unvanı]` gibi yer tutucu |
| 4 | Başvuru ve mesajlara dönüş süresi | Sizden gelecek; bilinmiyorsa süre yazılmaz |
