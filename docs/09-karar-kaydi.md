# 9. Karar kaydı ve yol haritası

Çalışma oturumlarında alınan kararlar, gerekçeleri ve sıradaki işler. Yeni oturumlar en üste eklenir.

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
| `/select-school` ve `/no-school`'da tema düğmesi kayboluyordu | Düğme, içeriği JS ile yazılan ad/e-posta alanının içindeydi | `AccountTests.Theme_button_stays_on_*` |
| Okul paneli 390 px'de yatay taşıyordu | `.ds-table-wrap` konumlandırılmadığı için mutlak konumlu gizli başlıklar kaydırma alanından çıkıyordu | `AccountTests.Signed_in_pages_have_no_horizontal_overflow_on_a_phone` |
| Release derlemesi Linux'ta başarısızdı | Tailwind komutuna ters bölülü yol gidiyordu | CI'daki Release derlemesi |
| `Dark_is_the_default…` testi makinenin temasına bağlıydı | Chromium artık "tercih yok" durumunu bildirmiyor | Testin kendisi düzeltildi |

### Bilinen küçük sorun

Okul paneli yüklenirken "Çıkış"a basılırsa `/login` yerine `/login?expired=1` açılabiliyor ve "Oturumunuzun süresi doldu" mesajı görünüyor.

### Yol haritası

1. ~~Git ve CI~~
2. **Hesap portalı** (`/hesap`): okullarım, davet kabul/ret, başvurularım, profil, güvenlik (şifre, oturumlar, isteğe bağlı 2FA), iletişim ve bildirimler; girişten sonraki yönlendirmenin `/hesap`'a geçmesi.
3. **Yayına hazırlık:** gerçek SMTP, HTTPS ve `ForwardedHeaders`, kalıcı Data Protection anahtarları, KVKK/Koşullar/Destek adresleri.
4. **Belgeler:** mimari ve kimlik doğrulama belgelerinin Faz 2 ve 3'e göre güncellenmesi.
5. **Okul modülleri:** sınıf/şube ve öğrenci kaydı; ardından ders programı, yoklama, not, duyuru. Özellikler sayfası bunların bir bölümünü şimdiden anlatıyor.
