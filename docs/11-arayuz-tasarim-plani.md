# 11. Kullanıcı deneyimi ve arayüz planı

> **Kapsam kararı (2026-12-24):** Özellik eklenmez veya çıkarılmaz; yalnızca mevcut ekranların tasarımı yenilenir. Bu belgede yeni işlev gerektiren öneriler (kurulum listesi, arama ve sayılar, 404 sayfası, HTML e-posta, "Hazırlanıyor" etiketleri gibi) bu kapsamın dışındadır, fikir olarak durur.
>
> **Durum:** Paneller ve hesap 2026-12-24'te, giriş ekranları ve tanıtım sitesi 2026-12-31'de yenilendi (bkz. 11.0). 11.1 ve sonrası, değişikliklerden **önceki** sürümün incelemesidir.
>
> **Tarih:** 2026-12-24. **İncelenen sürüm:** `737fcfb`.

## 11.0 Güncel durum

| Alan | Durum |
|---|---|
| Okul paneli `/dashboard` | 2026-12-31'de kaldırıldı; önce hesap sistemi (bkz. [karar kaydı](09-karar-kaydi.md)) |
| Yönetici paneli `/admin` | Yenilendi: durum filtreleri menüde, ayrıntı geniş ekranda listenin yanında |
| Hesap `/hesap…` | Yenilendi: ortak kabuk, bekleyen davet en üstte, iletişim ayarları tek sayfada |
| Başvuru ve davet | Yalnızca hatalar düzeltildi: adım çubuğu, telefonda tema düğmesi, davet kartı |
| Giriş, şifre, iki aşamalı doğrulama | Yenilendi: çıkmaza götüren davet düğmesi yerine açıklama; kurtarma kodunun kendi açıklaması; kilit uyarısı yalnızca hatadan sonra; bilgi paneli 1100 px altında gizlenir, formun altına düşmez |
| Ana sayfa, Özellikler, İletişim | Yenilendi: "Neden" ile "Roller" birleşti, modüller ızgara, adımlar bağlı sıra, SSS başlığın yanında; isteğe bağlı alanlar belirtildi |

**Sorunların durumu (11.3):** U6 ve U7 çözüldü. U2 kısmen: bölümler ayrıldı, ancak karşılama veya kurulum yönlendirmesi yok (kapsam dışı). U4 kısmen: girişteki çıkmaz kapandı; 404 sayfası, alt bilgideki "Davetle katıl" ve ayarlanmamış yasal bağlantılar açık. U1, U3, U5 ve U8 açık.

**Teknik bulgular (Ek B):**

| Durum | Bulgular |
|---|---|
| Çözüldü | B1–B5, B7–B10, B12–B15 |
| Kısmen | B6: tanıtım, giriş ve başvuru ekranlarında telefonda bütün denetimler en az 44 px (testli); panellerdeki sayfalama ve bazı metin düğmeleri küçük. B11: durum etiketleri geldi; yönetim geçmişinde ret kaydı hâlâ yeşil. B17: tek sekme bileşeni kaldı, `ds-card-sub` ve `ds-invite-school` tanımlandı. B18: hesap ortak parçaları kullanıyor, panel ve yönetim `<head>` ile başlığı hâlâ kopyalıyor. B19: 1024 px kontrol edildi |
| Kısmen | B16: tanıtım sitesi ve giriş bilgi paneli Ek A ölçeğine yaklaştırıldı; panellerde açık |

**Sıradaki iş:** 11.9'daki kararlar; özellikle hazır olmayan modüllerin sitede nasıl anlatılacağı (U1).

## 11.1 Neye baktık

Bir okulun hikâyesi gerçek tarayıcıda baştan sona yürütüldü: başvuru → onay → müdürün ilk girişi → öğretmen daveti → öğretmenin ilk ekranı. 17 sayfanın tamamı, ara adımları ve ulaşılabilen hata/boş durumlarıyla incelendi. Her ekranda üç soru soruldu:

1. Kullanıcı nerede olduğunu ve ne yapması gerektiğini hemen anlıyor mu?
2. İşini en az adımla, yanlış yapmadan bitirebiliyor mu?
3. Bittiğinde ne olduğunu ve sırada ne olduğunu biliyor mu?

**Genel sonuç:** Formlar sade, dil nazik, görünüm düzenli. Sorun ekranların **aralarında**: kullanıcı bir işi bitirince boşlukta kalıyor, okul paneli hangi role ne sunacağını bilmiyor ve bazı ekranlar henüz var olmayan özellikleri vaat ediyor.

## 11.2 Kim, ne için geliyor

| Kişi | Asıl işi | Bugün yaşadığı |
|---|---|---|
| Okul müdürü (başvuran) | Okulunu sisteme almak | Form kolay; gönderdikten sonra takip edecek yeri ve süre bilgisi yok |
| Ana yönetici (onaylanan) | Okulunu kurmak, ekibini çağırmak | Boş tabloların, dört hazır rolün ve açık bir rol formunun önüne düşüyor; "önce şunu yapın" diyen yok |
| Öğretmen (davetli) | Dersini, yoklamasını görmek | Yoklama ve not vaadiyle katılıyor, karşısına kullanıcı ve yetki tablosu çıkıyor |
| Birden çok okulda çalışan | Doğru okula geçmek | Hesap ekranında kolay; okul panelinde "Okul değiştir" başlıkta kayboluyor |
| Platform yöneticisi | Başvuruları sırayla sonuçlandırmak | Bekleyen sayısı yok, arama yok, karar verince liste boşalıp ayrıntı altta kalıyor |

## 11.3 En önemli deneyim sorunları

Etki sırasına göre.

**U1. Var olmayan özellikler vaat ediliyor.** Ana sayfa, Özellikler, giriş, başvuru ve davet ekranları yoklama, not, ders programı, sınıf ve duyuru anlatıyor. Davet ekranı öğretmene "Okulunuza katıldığınızda bu araçlar hazır olacak" diyor. Bu modüller henüz yok. İlk girişte yaşanan hayal kırıklığını hiçbir görsel düzenleme kapatmaz.

**U2. Okul panelinin ilk ekranı kimseye "sırada ne var" demiyor.** Müdür için kurulum sırası, öğretmen için karşılama yok. Öğretmen, işine yaramayan "Roller ve yetkiler" tablosunu görüyor.

**U3. İlk kez gelen kişiye eski kullanıcı gibi davranılıyor.** Onaylanan müdür "Yeni şifrenizi belirleyin… açık olan tüm oturumlarınız kapatılır" ve "Birkaç dakika içinde tekrar içeridesiniz" metinlerini görüyor. Sonra "Tekrar hoş geldiniz" ekranında az önce belirlediği şifreyi yeniden yazıyor. Otomatik üretilen kullanıcı adını da ancak e-postada görüyor.

**U4. Yol çıkmaza giriyor.**
- Girişteki büyük "Davet bağlantımla hesap oluştur" düğmesi, bağlantısı olmayan herkesi "Davet bağlantısı açılamadı" ekranına götürüyor. Alt bilgideki "Davetle katıl" da öyle.
- Yanlış adres yazan kişi tasarımlı bir sayfa yerine ham sistem metni (JSON) görüyor. Adresi henüz ayarlanmamış KVKK, Koşullar ve Destek bağlantılarında da aynısı oluyor.
- Başvurusunu bitiren, hesabı olmayan kişiye tek seçenek olarak "Giriş ekranına dön" sunuluyor.
- "E-posta: Doğrulanmadı" yazıyor ama ne yapılacağı yazmıyor.

**U5. Bekleyen kişi bilgilendirilmiyor.** Başvurunun ne kadar sürdüğü yazmıyor. Aynı başvuru için bitiş ekranı "İnceleniyor: Devam ediyor", hesap sayfası "İnceleniyor: Bekliyor" diyor.

**U6. Telefonda okul yönetilemiyor.** "Askıya al", "Düzenle", "Sil" ekranın dışında kalıyor ve kaydırılabildiği anlaşılmıyor. Müdürün paneli telefonda en sık açacağı ekran bu.

**U7. Tehlikeli işlemler sıradan duruyor.** Her rol satırında kırmızı "Sil" var; kullanıcıyı askıya almak bir tık ve standart bir tarayıcı kutusu uzakta. Sonucun ne olacağı kısa bir cümleyle geçiyor.

**U8. Dil yer yer sisteme ait.** Aynı kişi için "kullanıcı", "üye", "üyelik" kullanılıyor. Durumlar ("Etkin", "Aktif", "Alındı", "Yeni") ekrandan ekrana değişiyor. "Kurum kodu"nun nereden bulunacağı yazmıyor.

## 11.4 Hedef deneyim

### Başvuran: gönder ve içi rahat etsin

- Birinci adımda beklenti: "Yaklaşık 3 dakika. Kurum kodunuz yanınızda olsun." Kurum kodunun altında kısa açıklama.
- Bilgiler tarayıcıda zaten korunuyor; bunu söyle: "Yazdıklarınız bu sekmede saklanır."
- Bitiş ekranı: başvuru numarası **öne çıkar ve kopyalanır**, sonucun hangi adrese geleceği açıkça yazılır, tahmini süre belirtilir, birincil eylem "Ana sayfaya dön" olur. Girişliyse "Başvurumu takip et".

### Ana yönetici: on dakikada kurulum

İlk ekran bir karşılama ve kısa bir yapılacaklar listesi olur; tamamlanınca kaybolur.

```text
Hoş geldiniz, Ayşe                              Atatürk Anadolu Lisesi · Ana yönetici

Okulunuzu hazırlayalım                                              1 / 3 tamam
 ✓  Okulunuz açıldı
 →  Ekibinizi davet edin          Öğretmen ve personele e-posta gönderin   [Davet et]
 ·  Rolleri gözden geçirin        Hazır roller çoğu okul için yeterlidir   [Rollere bak]

Kullanıcılar  1        Bekleyen davetler  0        Roller  5
```

Menü: **Ana sayfa, Kullanıcılar, Davetler, Roller**. Sınıf, yoklama ve not modülleri hazır oldukça buraya eklenir.

### Öğretmen: kendine ait bir ekran

```text
Hoş geldiniz, Mert
Atatürk Anadolu Lisesi’nde Öğretmen olarak görevlisiniz.

Ders ve yoklama ekranlarınız hazırlanıyor.
Kullanıma açıldığında burada göreceksiniz.

[Profilimi tamamla]      Okuldaki kişiler →
```

Rol ve yetki tablosu öğretmene gösterilmez. Metin, modüllerin gerçek takvimine göre yazılır; tarih verilmez.

### Platform yöneticisi: sırayı bitir

- Filtrelerde sayı: "Yeni (4)", "İnceleniyor (2)". Varsayılan sıra en eski başvuru.
- Okul adı, kurum kodu ve başvuru numarasıyla arama.
- Geniş ekranda liste solda, ayrıntı sağda. Karar verildikten sonra "Okul açıldı" mesajı ve **"Sıradaki başvuru"**.
- "Onayla ve okulu aç" ile "Reddet" aynı satırda yan yana durmaz; ret açıklaması yalnızca ret seçilince sorulur.

### Herkes: hata ve boşluk da deneyimin parçası

| Durum | Kullanıcı ne görmeli |
|---|---|
| Yanlış adres | "Bu sayfayı bulamadık", ana sayfa ve giriş bağlantısı |
| Bağlantısız davet | "Davetiniz e-postanızda", gereksiz klasörü ipucu, "Okul yöneticinizden yeniden isteyin" |
| Süresi dolan davet | Ne olduğu ve kimin yenileyebileceği |
| Boş liste | Neden boş olduğu ve tek bir sonraki adım; boş tablo başlıkları gösterilmez |
| Yükleniyor | İçerik gelene kadar yer tutucu; zıplama olmaz |
| İşlem bitti | Ne değiştiği ve gerekiyorsa sıradaki adım |

## 11.5 Sayfa sayfa

Öncelik: **1** önce yapılmalı, **2** belirgin iyileşme, **3** cila.

| Sayfa | İyi çalışan | Kullanıcının takıldığı yer | Yapılacak | Öncelik |
|---|---|---|---|---|
| Ana sayfa `/` | Başlık net, örnek panel anlaşılır, SSS yararlı | Hazır olmayan modüller; çok uzun ve tekdüze | Vaatleri gerçeğe uydur; "Neden" ve "Roller" bölümlerini birleştir; bölümleri sıkılaştır | 1 |
| Özellikler | Taraması kolay liste | Hepsi hazırmış gibi | Hazır olanlar önce; diğerleri "Hazırlanıyor" etiketiyle ayrı | 1 |
| İletişim | Kısa form, hatalar yerinde | Zorunlu/isteğe bağlı ayrımı yok; "en kısa sürede" belirsiz | Okul adı ve telefona "isteğe bağlı" yaz; gerçek dönüş süresini belirt | 2 |
| Giriş | Tek odak, hata anlaşılır | "Davet bağlantımla" düğmesi çıkmaza götürüyor | Düğme yerine metin: "Davet mi aldınız? E-postanızdaki bağlantıyı açın." | 1 |
| Şifremi unuttum | En iyi akış: gizlenmiş adres, geri sayım, başka adres deneme | "Giriş ekranına dön" birincil; kullanıcı aslında e-postasına gitmeli | Dönüşü ikincil yap | 3 |
| Şifre belirleme | Kural önceden yazılı | İlk kez gelen müdüre "yenileme" dili; sonra yeniden giriş | İlk kurulum için ayrı metin; kullanıcı adını göster; girişte e-postayı hazır getir | 1 |
| İki aşamalı doğrulama | Altı kutu, kurtarma yolu var | Kurtarma koduna geçince açıklama hâlâ "6 haneli kod" diyor | Açıklamayı moda göre değiştir; kilit uyarısını yalnızca hatadan sonra göster | 2 |
| Başvuru 1–4 | Adımlar küçük, özet düzenlenebilir | Telefonda ilerleme çubuğu dolmuyor; süre ve kurum kodu ipucu yok | 11.4'teki akış | 1 |
| Başvuru bitti | Durum listesi güven veriyor | Numara silik, süre yok, tek çıkış giriş ekranı | 11.4'teki bitiş ekranı | 1 |
| Davet | Kim, hangi okul, hangi rol belli | Okul adı ile cümle bitişik ("LisesiAyşe Yılmaz"); olmayan araçlar vaat ediliyor | Davet kartını düzenle; paneli gerçek içerikle değiştir | 1 |
| Davet geçersiz | Neden belli | Çözüm yok | Kimden yeni davet isteneceğini yaz | 2 |
| Okul paneli | Bilgiler doğru | Yön yok, tek uzun sayfa, telefonda işlemler görünmüyor | 11.4'teki role göre ana sayfa ve menü | 1 |
| Yönetici paneli | Ayrıntı eksiksiz, geçmiş var | Sayı ve arama yok; karar sonrası boşluk; etiketle değer çok uzak | 11.4'teki sıra akışı | 2 |
| Hesap: genel bakış | Okula geçiş tek tık; boş durum en iyi örnek | Davet, okulların altında kalıyor | Bekleyen davet varsa en üstte göster | 2 |
| Hesap: okullarım | Net | Son kullanılan okul belli değil | Son girilen okulu ilk sıraya al | 3 |
| Hesap: başvurularım | Adımlar anlaşılır | "Yeni başvuru" bir sekme ama içinde yalnızca düğme var | Sekmeyi kaldır, sağ üste düğme koy; tahmini süreyi yaz | 2 |
| Hesap: profil | Kısa, açık | Sorun yok | Kaydedilince düğmeyi pasifleştir | 3 |
| Hesap: güvenlik | Adımlar güven veriyor, kapatma korumalı | Kurulum anahtarı ve kurtarma kodları elle kopyalanıyor | "Kopyala" ve "İndir" ekle | 2 |
| Hesap: iletişim | Metin açık | Üç sekmenin her birinde tek ayar; e-posta değişikliği için yol yok | Tek sayfada topla; "Değiştirmek için destekle görüşün" bağlantısı | 2 |
| E-postalar | Kısa, amaca yönelik | Düz metin; bağlantının tam süresi onay e-postasında yazmıyor | Süreyi yaz; düğmeli sade HTML sürüm ekle | 2 |
| Bulunamadı (404) | – | Ham sistem metni | Tasarımlı sayfa | 1 |

## 11.6 Dil kuralları

- Her yerde **kullanıcı**; "üye/üyelik" yalnızca kodda kalır. Yetki adları da buna uyar: "Kullanıcıları görme", "Kullanıcıları yönetme".
- Durumlar tek sözlükten: Başvuru **Alındı, İnceleniyor, Onaylandı, Okul açıldı, Reddedildi**. Kullanıcı **Etkin, Askıda**. Davet **Bekliyor, Kabul edildi, Süresi doldu, İptal edildi**.
- Düğme, sonucu söyler: "Kaydet" yerine "Rolü kaydet", "Tamam" yerine "Askıya al".
- Hata üç şeyi söyler: ne oldu, neden, şimdi ne yapmalı.
- Onay penceresi sonucu açıklar: "Can Aydın bu okula giremeyecek. Bilgileri silinmez, istediğinizde yeniden açabilirsiniz."

## 11.7 Uygulama sırası

Her aşama kullanıcıya görünen bir sonuç verir. Büyüklük: K küçük, O orta, B büyük.

| Aşama | Kullanıcı için sonuç | İçerik | Büyüklük |
|---|---|---|---|
| **1. Güven ve çıkmazlar** | Yanıltılmıyor, yolda kalmıyor | U1, U4; vaat metinleri, giriş ve davet yönlendirmesi, 404 sayfası, davet kartı, ilerleme çubuğu, telefonda tema düğmesi | O |
| **2. İlk karşılaşma** | Müdür ve öğretmen ilk ekranda ne yapacağını biliyor | U2, U3, U5; ilk şifre metni, başvuru bitişi, role göre panel ana sayfası, kurulum listesi | B |
| **3. Okulu yönetmek** | Panel telefonda da rahat | U6, U7; menülü panel, telefonda kart görünümü, onay pencereleri, rol ve davet ekranları | B |
| **4. Tek dil, tek görünüm** | Her ekran aynı ürün | U8; dil sözlüğü, ortak kabuk, Ek A'daki tasarım kuralları | O |
| **5. Hesap ve yönetim** | Sık işler daha az adım | Bekleyen davet önce, iletişim tek sayfa, yöneticide sayı/arama/sıradaki | O |
| **6. Tanıtım sitesi ve e-posta** | Daha kısa, daha ikna edici | Ana sayfa sıkılaştırma, e-posta şablonları | O |
| **7. Gerçek kullanıcıyla deneme** | Varsayımlar doğrulanır | 11.8 | K |

**Sunucu tarafında iş gerektirenler:** 404 sayfası, ilk kurulum ile şifre yenilemeyi ayırmak, yöneticide arama ve sayılar, son girilen okul, HTML e-posta. Diğerleri arayüz ve metin değişikliğidir.

## 11.8 İşe yaradığını nasıl anlarız

3–5 kişiyle (en az bir müdür, bir öğretmen) yardım etmeden denenir:

| Görev | Hedef |
|---|---|
| Okul başvurusu yap ve sonucu nereden öğreneceğini söyle | 4 dakika altında, doğru yanıt |
| İlk girişten sonra bir öğretmen davet et | 2 dakika altında, yardımsız |
| Telefondan bir kullanıcıyı askıya al ve geri aç | Yardımsız, yanlış tıklama yok |
| Öğretmen olarak katıl ve ekranda ne gördüğünü anlat | Beklentisiyle ekran örtüşüyor |

Hedefler başlangıç önerisidir; bugünkü süreler ölçülmedi.

## 11.9 Karar bekleyenler

| No | Karar | Öneri |
|---|---|---|
| 1 | Hazır olmayan modüller sitede nasıl anlatılsın? | "Hazırlanıyor" etiketiyle ayrı göster; ekran içi vaatleri kaldır |
| 2 | Başvuru ve mesajlara gerçekte kaç günde dönülüyor? | Bilgi sizden gelmeli; bilinmiyorsa süre yazılmaz |
| 3 | Okul paneli role göre ana sayfa ve menüye geçsin mi? | Evet |
| 4 | Siyah-beyaz kimlik korunsun mu? | Evet; renk yalnızca durum için |
| 5 | Ölçüler tasarım dosyasıyla birebir mi kalsın, Ek A'daki 12 basamaklı ölçeğe mi insin? | Ölçeğe insin; en büyük fark 60 → 56 px |

## 11.10 Sınırlar

Bu bir uzman incelemesidir; gerçek kullanıcıyla deneme yapılmadı. Gerçek telefon, Safari ve ekran okuyucu denenmedi. Mevcut hesapla davet kabulü, süresi dolmuş davet ve 2FA kurtarma kodlarının gösterildiği ekran yalnızca kod ve metin üzerinden incelendi.

## Ek A. Tasarım kuralları

> Geçerli yazı ve boşluk ölçeği: [12. Tipografi ve düzen planı](12-tipografi-ve-duzen-plani.md). Aşağıdaki iki bölümün yerini aldı.

Hedef kurallardır. Uygulananlar: `--field-b`, telefonda 16 px alan yazısı ve aşağıdaki kabuk, tablo, durum etiketi ve onay penceresi satırları. Yazı ve boşluk ölçeği, `--warn` ve yeni `--ok` değeri uygulanmadı.

### Renk

Yeni marka rengi eklenmez. Renk yalnızca anlam taşır ve her zaman metinle birlikte kullanılır.

| Değişken | Koyu | Açık | Kullanım |
|---|---|---|---|
| `--field-b` | değişmez | `#8A8F98` → `#7A7F88` | Alan kenarlığı, her yüzeyde en az 3:1 |
| `--ok` | değişmez | `#15803D` → `#146C35` | Etkin, tamamlandı |
| `--warn` (yeni) | `#E8B95B` | `#8A5A00` | Bekliyor, inceleniyor, süresi doluyor |
| `--err` | değişmez | değişmez | Hata, askıda, ret, silme |
| `--dim` | değişmez | değişmez | Yalnızca süs ve devre dışı öğe; bilgi taşıyan metinde yasak |

### Yazı

20 boyut 12 role iner. Ağırlıklar: 400 metin, 510 başlık ve düğme, 600 yalnızca logo ve form sayfası başlığı.

| Rol | px | Birleşen eski değerler |
|---|---|---|
| `caption` | 12 | 11, 12 |
| `small` | 13 | 13 |
| `ui` | 14 | 14 |
| `body` | 15 | 15 |
| `input` | 16 | 15 (alanlar), 16 |
| `title` | 18 | 17, 18 |
| `lead` | 20 | 19, 20 |
| `h3` | 22 | 22, 24 |
| `h2-sm` | 28 | 28, 30 |
| `h1-app` | 34 | 34 |
| `h2` | 40 | 40 |
| `display` | 56 | 56, 60 |

`dersium` filigranı (260/104 px) süs olarak ölçek dışında kalır. Satır yüksekliği: başlık 1,1 / arayüz 1,4 / metin 1,6. Tablo, tarih ve sayılarda `tabular-nums`; başlıklarda `text-wrap: balance`.

### Boşluk, köşe, ölçü

- **Boşluk:** 4, 8, 12, 16, 20, 24, 32, 40, 56, 72, 96, 128.
- **Köşe:** 10 (alan, küçük kutu), 16 (kart, pencere), 24 (büyük çerçeve), tam yuvarlak (düğme, etiket).
- **Kontrol yüksekliği:** 48 ana form, 44 varsayılan, 36 yalnızca masaüstünde yoğun tablo. Dokunmatikte (`pointer: coarse`) en az 44.
- **Metin içi bağlantı** boyut kuralının dışındadır; menü ve alt bilgi bağlantıları değildir.
- **Kırılımlar:** 640 (telefon), 900 (kenar menüsü), 1200 (geniş).

### Hareket

120 ms renk/üzerine gelme, 180 ms açılma, 120 ms kapanma. Yalnızca `opacity` ve `transform`. Sayfa girişlerinde animasyon yok. `prefers-reduced-motion` korunur.

### Bileşen kuralları

| Bileşen | Kural |
|---|---|
| Düğme | Her bölümde tek birincil eylem. Yıkıcı eylem kırmızı ve son sırada |
| Uygulama kabuğu | Okul paneli, yönetim ve hesap aynı başlık, kenar menüsü ve sayfa başlığını kullanır |
| Tablo | Yer varsa tablo, yoksa her satır etiketli kart. Ölçü ekran değil tablonun kendi genişliği: `.ds-table-wrap` 560 px, çok sütunlu `--wide` 780 px (`@container`). Hücreler `cell()` ile üretilir. İşlemler sağda, tek satır, dikey ortalı |
| Durum etiketi | `statusLabel(metin, ton)`; ton `ok` (dolu yeşil nokta), `wait` (içi boş nokta), `off` (gri nokta). Metin her zaman yazılır |
| Onay penceresi | `confirmAction()` (`lib/ui.js`), yerel `<dialog>`; başlık sonucu, düğme eylemi söyler ("Askıya al"). Odak "Vazgeç"te açılır, Escape kapatır, odak geri döner |
| Boş / yükleniyor / hata | Her listede üçü de tanımlı. Boş durum sonraki adımı, hata "Tekrar dene"yi gösterir |
| Bildirim | İşlem sonucu ilgili bölümde `role="status"`; ayrı bir bildirim kütüphanesi eklenmez |
| Liste + form | `ds-split-view`; 1200 px ve üstünde form listenin yanında, altında alt alta |
| Sekme / filtre | Sekme altı çizili, filtre hap biçimli. İki desen karıştırılmaz |

## Ek B. Teknik bulgular

Öncelik: **P1** kullanımı bozuyor, **P2** tutarsızlık veya zorluk, **P3** bakım.

| No | Öncelik | Bulgu | Kanıt |
|---|---|---|---|
| B1 | P1 | Başvuru ve davet ekranlarında mobil adım çubuğu hiç dolmuyor | `apply.js:90` ve `invite.js` `data-on=""` yazıyor; CSS `done`/`current` bekliyor |
| B2 | P1 | Başvuru ve davet ekranlarında telefonda tema düğmesi yok | Düğme, 900 px altında gizlenen `.ds-long` içinde; ölçüm: 0 görünür düğme. Masaüstünde de bağlantıya bitişik |
| B3 | P1 | Okul panelinde telefonda işlemler ekran dışında | Üye tablosu 767 px, görünen alan 316 px; kaydırılabildiğini gösteren işaret yok. Davet 642, rol 388, yönetim 566 px |
| B4 | P1 | `/dashboard` ve `/admin`'de `h1` yok | Ölçüm: 0; diğer bütün sayfalarda var |
| B5 | P1 | Telefonda form yazısı 15 px (açılır listeler dahil) | iOS Safari 16 px altındaki alana odaklanınca sayfayı yakınlaştırır |
| B6 | P1 | Dokunma hedefleri küçük | 390 px'de panel "Hesabım/Çıkış" 17 px, alt bilgi bağlantıları 16 px, SSS başlıkları 20 px, panel düğmeleri 40 px, sayfalama 36 px yüksek |
| B7 | P2 | Okul paneli, yönetim ve hesap üç ayrı uygulama gibi | Hesapta kenar menüsü, sayfa başlığı ve avatar var; diğerlerinde "·" ile ayrılmış bağlantılar ve tek uzun sayfa |
| B8 | P2 | Panel başlığı boş "·" ile başlıyor | `#user-label` hiçbir JS dosyasında doldurulmuyor |
| B9 | P2 | "Yeni rol" formu hep açık, üye/davet/rol tek sayfada | 390 px'de sayfa 2341 px; satır içi düzenleme tabloyu büyütüyor |
| B10 | P2 | Tablo işlem sütunu hizasız | Metin üstte, 40 px düğme altta; üye satırında iki işlem alt alta ve satır yüksekliği iki katı |
| B11 | P2 | Durumlar düz metin | "Etkin", "Askıya alındı", "Reddedildi" aynı görünüyor; hesapta etiket var, panelde yok. Yönetim geçmişinde ret kaydı da yeşil "tamamlandı" noktasıyla çiziliyor |
| B12 | P2 | 7 yerde tarayıcının `confirm()` kutusu | `dashboard.js` 2, `admin.js` 2, `account-security.js` 2, `account-schools.js` 1; stil, tehlike vurgusu ve net düğme adı yok |
| B13 | P2 | Açık temada alan kenarlığı 3:1 altında | `--field-b`: `--surf` üstünde 2,95, `--surf2` üstünde 2,72 |
| B14 | P2 | Genel bakışta "Tümü" düğmesi başlığın yanından alt satıra düşüyor | `.ds-section-head` sarıyor; yanındaki kartta aynı düğme sağda |
| B15 | P2 | Yönetim ayrıntısında etiket ile değer arası çok açık | 946 px satırda biri solda biri sağda; gözle eşleştirmek zor |
| B16 | P3 | Ölçek dağınık | 20 yazı boyutu, 10 köşe yarıçapı, 24 boşluk değeri, 12 harf aralığı |
| B17 | P3 | Aynı iş için iki bileşen, ölü ve tanımsız sınıflar | `ds-tab`/`ds-tablist`, `ds-card`/`ds-section`. Kullanılmayan: `ds-card`, `ds-card-head`, `ds-card-title`, `ds-corners`, `--shadow`. Tanımsız: `ds-card-sub`, `ds-invite-school`, `ds-status-number`, `ds-account-header` |
| B18 | P3 | 8 sayfa ortak parçaları kullanmıyor | Giriş ailesi, panel ve yönetim `<head>` ile başlığı kopyalıyor. B2 ve B8 bu tür kopyalardan çıktı |
| B19 | P3 | Tek kırılım noktası (900 px) | 901–1100 px arasında dar masaüstü düzeni ayrıca ele alınmamış; görsel kontrol edilmedi |

## Ek C. Test

| Ne | Nasıl |
|---|---|
| Yeni otomatik kontroller | Her sayfada tek görünür `h1`; mobil adım durumu; 390 px'de tema düğmesi; alanlarda en az 16 px; dokunma hedefi; tabloda yatay kaydırma olmaması |
| Güncellenen testler | Onaylar `UiSteps.AnswerDialogAsync`, panel bölümleri `UiSteps.OpenViewAsync` ile. 390 px testi panelin üç bölümünü ve tabloların yana kaymadığını denetler |
| Değişmemesi gerekenler | API, CSRF, yetki ve CSP testleri. Bunlar bozulursa aşama durur |
| Her aşama sonunda | Release derlemesi ve bütün testler |

2026-12-24 sonucu: yenilemeden önce ve sonra 239 test geçti (42 arayüz/uçtan uca, 197 diğer).
