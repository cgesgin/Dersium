# 12. Tipografi ve düzen planı

> **Durum:** Onaylandı ve uygulandı: başlıklarda Schibsted Grotesk, hesapta sekmesiz bölümler, sitede "Hazırlanıyor" ayrımı. İşlev gerektiren ilk şifre metni ve başvuru bitiş ekranı açık. **Tarih:** 2026-12-31.
> Onaylanırsa [11. belgedeki](11-arayuz-tasarim-plani.md) Ek A'nın **Yazı** ve **Boşluk, köşe, ölçü** bölümlerinin yerini alır. Renk, bileşen ve hareket kuralları geçerli kalır.

## 12.1 Amaç ve sınır

Yazılar rahat okunsun, her ekranda neyin önemli olduğu ilk bakışta anlaşılsın, ekranlar aynı ürüne ait görünsün.

Siyah-beyaz kimlik, açık/koyu tema ve mevcut işlevler korunur. Yeni özellik eklenmez, sunucu tarafı değişmez.

## 12.2 Bugünkü durum

2026-12-31'de çalışan uygulamada, 1440 ve 390 px genişlikte, açık temada ölçüldü. İncelenen sayfalar: ana sayfa, Özellikler, İletişim, giriş, başvurunun ilk adımı ve hesabın dört sayfası.

| No | Sorun | Kanıt |
|---|---|---|
| T1 | Yazılar küçük | Ana sayfadaki metin öğelerinin %45'i 12–13 px. Telefonda hesap genel bakışında bu oran %55 |
| T2 | Kademeler birbirine çok yakın | Hesapta kart başlığı 17, metin 14–15 px; başlık metinden zor ayrılıyor |
| T3 | Ölçek dağınık | CSS'te süs dışında 14 yazı boyutu, 4 ağırlık (400, 510, 560, 600), 16 satır yüksekliği, 12 harf aralığı |
| T4 | Başlıklar aileden aileye değişiyor | Site başlıkları 510, giriş ve hesap başlıkları 600 ağırlıkta |
| D1 | Site bölümleri aynı kalıpta | Ana sayfada bölümler üst üste küçük etiket, solda başlık, sağda açıklama düzeninde; hiçbiri öne çıkmıyor |
| D2 | Anlam taşımayan süsler | Sıra belirtmeyen listelerde 01–04 numaraları, "ROL 01" etiketleri, köşelerdeki "+" işaretleri |
| D3 | Hesapta aynı başlık üç kez | Menü, sayfa başlığı ve kart: "Okullarım"; sayfa, sekme ve kart: "Şifre" |
| D4 | Hesapta geniş ekranda boşluk sağda birikiyor | 1192 px alanın 880 px'i kullanılıyor, içerik sola yaslı |
| D5 | Telefonda hesap menüsü iki satır | Altı küçük bağlantı, içerikten önce yaklaşık 100 px yer kaplıyor |
| D6 | Tema düğmesi öne çıkıyor | "Koyu tema" yazısı her üst çubukta ana eylemlerle yarışıyor |
| D7 | Ana sayfa telefonda uzun | 7267 px, yaklaşık 9 ekran |

## 12.3 Yazı tipi

Metin için **Inter** kalır: küçük boyutta okunaklı ve zaten yüklü. Yenilik başlıklarda.

| Seçenek | Başlıklar | Etkisi | Ek yük |
|---|---|---|---|
| **A (öneri)** | Schibsted Grotesk 600 | Bugünküne göre daha belirgin, yine de ciddi ve sakin | En çok 66 KB |
| B | Bricolage Grotesque 600 | Daha karakterli ve sıcak; resmî ekranlarda fazla dikkat çekebilir | En çok 58 KB |
| C | Inter 600 | En az değişiklik; yalnızca ölçek ve düzen yenilenir | Yok |

İki yeni yazı tipinin de Türkçe karakterleri (ç ğ ı ö ş ü, İ, â) dosyalarında denetlendi. Dosyalar Inter gibi kendi sunucumuzdan verilir, CSP değişmez; lisans metni (OFL) yanına konur.

## 12.4 Yazı ölçeği

14 boyut 9 role iner. Parantez içi telefon değeridir.

| Rol | Boyut | Satır | Yazı tipi, ağırlık | Nerede |
|---|---|---|---|---|
| `display` | 64 (42) | 1,04 | Başlık 600 | Site sayfalarının ana başlığı |
| `h2` | 40 (30) | 1,1 | Başlık 600 | Site bölüm başlıkları |
| `page` | 32 (28) | 1,15 | Başlık 600 | Giriş, başvuru, hesap ve yönetim sayfa başlığı |
| `h3` | 24 (22) | 1,25 | Başlık 600 | Modül ve soru grubu başlıkları |
| `title` | 20 (18) | 1,3 | Başlık 600 | Kart ve ayar bölümü başlığı |
| `lead` | 20 (18) | 1,5 | Inter 400 | Site başlığının altındaki açıklama |
| `body` | 16 | 1,6 | Inter 400 | Metin, form alanı |
| `ui` | 15 | 1,4 | Inter 500 | Düğme, menü, etiket, tablo |
| `caption` | 13 | 1,45 | Inter 400 | Tarih, ipucu, alt bilgi. **Daha küçüğü yok** |

- Ağırlıklar yalnızca 400, 500 ve 600.
- Harf aralığı üç değer: `display` ve `h2` −0,025em, diğer başlıklar −0,015em, metin 0.
- Satır uzunluğu en çok 65 karakter. Başlıklarda `text-wrap: balance`, paragraflarda `pretty`.
- Tablo, tarih ve kodlarda `tabular-nums`.
- Büyük harfli, aralıklı etiketler kalkar.
- Logo ve `dersium` filigranı ölçeğin dışındadır.

## 12.5 Boşluk ve ızgara

- **Boşluk:** 4, 8, 12, 16, 24, 32, 48, 64, 96, 128. Kural: ilişkili öğeler yakın, gruplar uzak. Başlık ile kendi metni 8–12, iki grup arası 32–48.
- **Genişlik:** site ve hesap içeriği en çok 1120 px. Kenar payı 32, telefonda 20.
- **Site ızgarası:** 12 sütun. Sağ sütun her bölümde aynı hizadan başlar.
- **Köşe:** 10 (alan), 16 (kart), 24 (büyük çerçeve), tam yuvarlak (düğme).
- **Kart yalnızca gerektiğinde:** tıklanan ya da kendi başına duran öğe için. Form ve ayar bölümleri çizgiyle ayrılır.

## 12.6 Ekran ekran

| Ekran | Yapılacak |
|---|---|
| Üst çubuk (hepsi) | Tema düğmesi ikon olur; erişilebilir adı ve 44 px alanı korunur |
| Ana sayfa | Büyük başlık ve tek ana eylem; örnek panel ilk ekranda görünür. Bölümler farklı düzenler alır: roller sade liste, modüller ızgara, adımlar numaralı sıra. Numara yalnızca adımlarda kalır |
| Özellikler | Modül adı `h3`, maddeler 16 px ve tek sütun; numaralar kalkar. Roller iki sütunlu sade liste |
| İletişim | Form ve bilgiler aynı ızgarada; form alanları 16 px |
| Giriş, şifre, 2FA | Başlık `page`; sağ panel sadeleşir: tek başlık, tek cümle, dört kısa satır |
| Başvuru, davet | Aynı form düzeni; adım çubuğunda yazılar 15 px, özet satırları 16 px |
| Hesap: ayarlar | Solda başlık ve açıklama, sağda form. Sekmeler kalkar; Güvenlik'te şifre, 2FA ve oturumlar alt alta durur. Eski `#oturumlar` gibi bağlantılar ilgili bölüme iner |
| Hesap: genel bakış | Okullar geniş sütunda, başvuru durumu dar sütunda. Menüyü tekrarlayan "Hesap ayarları" kartı kalkar |
| Hesap: telefon | İki satırlık menü yerine tek satır: bulunulan sayfa ve açılır menü |
| Yönetim | Yalnızca yazı ölçeği ve boşluklar; liste ve ayrıntı düzeni kalır |

## 12.7 Uygulama sırası

Her aşama tek başına gözden geçirilebilir ve ayrı commit olur. Büyüklük: K küçük, O orta, B büyük.

| Aşama | İçerik | Büyüklük | Bitti sayılır |
|---|---|---|---|
| **1. Temel** | Yazı tipi dosyaları, yazı ve boşluk değişkenleri, bütün CSS'in bunlara geçmesi | O | CSS'te ölçek dışı yazı boyutu yok; hiçbir ekranda taşma yok |
| **2. Hesap** | Ayar düzeni, genel bakış, telefon menüsü, tema ikonu | B | Başlık tekrarı yok; menü telefonda tek satır |
| **3. Giriş ve başvuru** | Form düzeni, sağ panel, başvuru ve davet adımları | O | Bütün form ekranları aynı ölçüleri kullanıyor |
| **4. Tanıtım sitesi** | Ana sayfa, Özellikler, İletişim, alt bilgi | B | Ana sayfa telefonda en çok 6000 px |
| **5. Yönetim ve son kontrol** | Yönetim ölçüleri, iki tema, 390/768/1024/1440 px, klavye | K | Release derlemesi uyarısız, bütün testler geçiyor |

Hesap ikinci sırada, çünkü şu anki öncelik hesap sistemi. 11. belgede açık duran ilk şifre metni ve başvuru bitiş ekranı 3. aşamada birlikte ele alınabilir; işlev gerektirdikleri için ayrıca onaylanmalıdır.

### Ölçülebilir hedefler

| Ölçü | Bugün | Hedef |
|---|---|---|
| Yazı boyutu sayısı (süs hariç) | 14 | 9 masaüstü rolü |
| En küçük yazı | 12 px | 13 px |
| Ana sayfada 13 px ve altı öğe oranı | %45 | en çok %20 |
| Hesap genel bakışında, telefonda aynı oran | %55 | en çok %25 |
| Ana sayfa, telefon yüksekliği | 7267 px | en çok 6000 px |

### Testler

- Yeni: ölçek dışı yazı boyutu ve 13 px altı metin bulunmaması; telefonda hesap menüsünün klavyeyle açılıp kapanması.
- Güncellenecek: tema düğmesini yazısından, Güvenlik ve Okullarım bölümlerini sekmesinden bulan tarayıcı testleri.
- Değişmeyecek: API, yetki, CSRF ve CSP testleri.

## 12.8 Riskler

- **Yazılar büyüyünce** uzun Türkçe sözcükler telefonda taşabilir. 390 px kontrolü her aşamada yapılır.
- **Tasarım dosyasından uzaklaşma:** ekranlar artboard'larla artık birebir olmaz; referans bu belge olur.
- **İkinci yazı tipi** ilk açılışta başlığın kısa süre değişmesine yol açabilir; dosya önceden yüklenir ve gerçek bağlantıda kontrol edilir.

## 12.9 Karar bekleyenler

| No | Karar | Öneri |
|---|---|---|
| 1 | Başlık yazı tipi: A, B, C | A |
| 2 | Hesaptaki sekmeler kalkıp bölümler alt alta gelsin mi? | Evet |
| 3 | Hazır olmayan modüller "Hazırlanıyor" diye ayrılsın mı? | Evet; 4. aşamadan önce gerekli |
