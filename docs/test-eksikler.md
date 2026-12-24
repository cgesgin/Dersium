# Eksik ve tamamlanmamış testler

> **Güncelleme (2026-12-24):** `EndToEnd/` sistem testleri eklendi. Aşağıdakilerden şunlar artık otomatik test ediliyor: süresi dolmuş 2FA, aynı başvurunun ve aynı davetin eşzamanlı gönderimi, yarım kalan okul kurulumunun `provision` ile tamamlanması, giriş hız sınırı, uç noktaların CSRF koruması (`CsrfCoverageTests`). Tarayıcıda: başvuru → onay → etkinleştirme → davet → yeni üye zinciri, reddetme, rol oluşturma/düzenleme, üye askıya alma, okul değiştirme, mevcut hesapla davet kabulü; 390 px'de hesap portalı ve okul paneli; hesap portalında şifre değişimi, oturum kapatma, 2FA kurma/kapatma, davet kabul/ret. Kalan maddeler geçerlidir.

Tarih: 2026-12-18. Dal: `feature/authentication` (commit edilmedi).

Test aşaması kullanıcının isteği üzerine bu noktada kapatıldı. Aşağıdaki maddeler **çalıştırılmadı ya da yalnızca kısmen doğrulandı**. Yapılan ve geçen testler için bkz. [test-raporu.md](test-raporu.md).

## 1. Otomatik entegrasyon testi olmayanlar

| Konu | Eksik olan | Not |
|---|---|---|
| 2FA zaman aşımı | Bekleyen 2FA oturumunun **süre dolunca** reddi (`challenge_expired`, zamana bağlı) | Şu an yalnızca kullanılmış oturumun yeniden kullanımı test ediliyor. Sahte saat (`TimeProvider`) ile yazılmalı. |
| Eşzamanlılık | Aynı başvurunun iki istekte aynı anda gönderilmesi; aynı davetin iki tarayıcıda aynı anda kabulü | Kod veritabanı kısıtları ve atomik "claim" ile korunuyor ama paralel test yok. |
| Kurulum hatası | Onaydan sonra okul kurulumunun başarısız olması ve `/api/admin/applications/{id}/provision` ile yeniden deneme | Hata enjeksiyonu gerekiyor. |
| Davet: yeni hesap + e-posta | Yeni kullanıcı yolunda e-posta uyuşmazlığı | Mevcut kullanıcı yolu test edildi (`invitation_email_mismatch`). Yeni hesapta e-posta davetten sabit geliyor; ayrı test yok. |
| CSRF | Faz 2'de eklenen **her** POST/PUT/DELETE uç noktası için CSRF belirteci olmadan reddedilme | CSRF ara katmanı genel. Faz 1 testleri bunu doğruluyor; yeni uç noktalar tek tek denenmedi. |
| Güvenlik olay kaydı | Her olay türünün (giriş, çıkış, 2FA, okul değişimi, davet kabulü, hesap durumu) kayda düştüğü ve hassas veri içermediği | Yalnızca `password_reset.email_failed` olayı test edildi. |
| Kayıt saklama | Güvenlik kayıtlarının saklama süresi ve temizliği | Temizlik `ExpiredSessionCleanupService` içinde var; testi yok. |
| Hız sınırı | Herkese açık formlarda hız sınırı (giriş, şifremi unuttum, başvuru) | Testlerde sınır bilinçli olarak yükseltildi; ayrı test yazılmadı. |
| Hesap durumu değişiklikleri | CLI ile pasifleştirme/kilit açma sonrası açık oturumların düşmesi | Faz 1'de giriş tarafı test edildi; Faz 2 oturum etkisi test edilmedi. |

## 2. Tarayıcıda (uçtan uca) doğrulanmayanlar

- **Tasarım karşılaştırması:** Ekranlar tasarım çalışma alanına göre yapıldı ama artboard'larla **piksel bazında yan yana karşılaştırma yapılmadı**. Ölçülebilen değerler (yazı tipi, 48–50 px girdi yüksekliği, 10 px yarıçap, 900 px altında panelin gizlenmesi) otomatik olarak kontrol edildi.
- **390 px mobil:** Yalnızca giriş, şifremi unuttum, başvuru (1. adım) ve okul yok ekranları ölçüldü. İki adımlı doğrulama, okul seçimi, başvuru 2–5. adımlar, davet 1–2 ve parola sıfırlama ekranları mobilde ayrıca kontrol edilmedi.
- **Arayüz akışları:** Yönetici panelinden **reddetme**, pano üzerinden **rol oluşturma/düzenleme**, **üye askıya alma**, **okul değiştirme** (çok okullu kullanıcı) ve **mevcut hesapla daveti kabul** tarayıcıda denenmedi. Bunların API tarafı otomatik testlerle doğrulandı.
- **Klavye:** Sekme sırası ve odak halkası yalnızca giriş ekranında denendi. Diğer ekranlarda ve 2FA kutularında klavye gezintisi denenmedi.
- **Ekran okuyucu:** Hiç denenmedi (yalnızca etiket, `aria-invalid` ve `aria-describedby` bağları kontrol edildi).
- **Tarayıcı çeşitliliği:** Yalnızca headless Microsoft Edge (Chromium). Firefox ve Safari denenmedi.

## 3. Ortam / yapılandırma doğrulamaları

- **Gerçek e-posta gönderimi:** Gönderici, yerel bir SMTP sunucusuna karşı otomatik test ediliyor (`Deployment/SmtpDeliveryTests`). Gerçek bir SMTP sağlayıcısıyla, geçerli sertifikalı STARTTLS ve kullanıcı adı/parolayla denenmedi.
- **Production ayarları:** `Secure` çerezler, yeniden başlatmada korunan oturum ve vekil sunucu başlıkları, uygulama ayrı bir süreçte `Production` ortamında çalıştırılarak test ediliyor (`Deployment/`). Gerçek bir vekil sunucu ve TLS sertifikasıyla denenmedi.
- **Gerçek doğrulama uygulaması:** TOTP, RFC 6238 test vektörüyle ve kendi hesaplayıcımızla, QR kodu `ZXing.Net` ile doğrulandı. Google/Microsoft Authenticator ile QR okutma denenmedi.
- **Yük / performans:** Her istekte üyelik yeniden doğrulaması yapılıyor; yük altında ölçülmedi.

## 4. Tamamlanmamış dokümantasyon

`docs/` altındaki mimari, kurulum ve kimlik doğrulama belgeleri **Faz 2'ye göre henüz güncellenmedi**. Okullar modülü, çoklu kiracılık, 2FA kurulumu (`users grant-platform-admin`, `users totp-setup`), e-posta yapılandırması ve yeni migration komutları belgelerde eksik. Kısa kullanım bilgisi [test-raporu.md](test-raporu.md) içinde.
