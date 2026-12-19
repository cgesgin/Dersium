# 8. Tanıtım sitesi (Faz C)

Giriş yapmadan açılan sayfalar: ana sayfa, Özellikler ve İletişim. Tasarım kaynağı: Dersium tasarım çalışması
(Home, HomeMobile, Features, FeaturesMobile, Contact, ContactMobile, MenuMobile artboard'ları).

## 8.1 Sayfalar ve adresler

| Adres | Dosya | Not |
|---|---|---|
| `/` | `Pages/home.html` | Hero + örnek panel, Neden Dersium, Roller, Modüller, Nasıl çalışır (`#nasil`), Tek hesap, Güven, Sık sorulanlar (`#sss`), son çağrı |
| `/ozellikler` | `Pages/features.html` | Altı modül ve "Kimler kullanır" |
| `/iletisim` | `Pages/contact.html` | İletişim bilgileri + mesaj formu |
| `/kvkk`, `/kosullar`, `/cerez`, `/destek` | — | Yapılandırılmış dış adrese yönlendirir; adres yoksa 404 |

Eski geliştirme sayfası `wwwroot/index.html` (ve `js/main.js`) kaldırıldı; `/` artık ana sayfadır.

Ana sayfadaki panel ve "Okullarınız" kartı **örnek görünümdür** (`ÖRNEK GÖRÜNÜM` etiketi, `role="img"`):
gerçek okul ya da kullanıcı verisi göstermez.

## 8.2 Ortak parçalar (sunucu tarafında birleştirme)

Üst menü, mobil menü, son çağrı ve alt bilgi her sayfada tekrar yazılmaz. `HtmlPages.RenderAsync` sayfayı
sunarken:

- `<!--#include ad -->` işaretini `Pages/_partials/ad.html` içeriğiyle değiştirir
  (`site-head`, `site-header`, `site-cta`, `site-footer`);
- `<!--#slot ad -->` işaretini uç noktanın ürettiği HTML ile değiştirir. Yapılandırmadan gelen her değer
  `HtmlEncoder` ile kodlanır.

| Slot | İçerik |
|---|---|
| `footer-legal` | "Yasal" sütunu: yalnızca adresi yapılandırılmış bağlantılar. Hiçbiri yoksa sütun gösterilmez. |
| `contact-info` | E-posta, Telefon, Adres, Çalışma saatleri satırları. Boş değer satırıyla birlikte gizlenir. |
| `kvkk-consent` | KVKK onay metni; `App:KvkkUrl` varsa bağlantılı. |

Böylece sayfalar JavaScript olmadan da doğru içerikle açılır ve ziyaretçi hiçbir zaman `[E-POSTA ADRESİ]`
gibi ham yer tutucu görmez.

## 8.3 Yapılandırma

```json
"App": {
  "KvkkUrl": "", "TermsUrl": "", "CookiePolicyUrl": "", "SupportUrl": ""
},
"Site": {
  "Contact": {
    "Email": "",        // [E-POSTA ADRESİ]
    "Phone": "",        // [TELEFON]
    "Address": "",      // [ŞİRKET ADRESİ]
    "Hours": "",        // [SAAT ARALIĞI] – "Hafta içi {Hours}" olarak gösterilir, ör. "09.00–18.00"
    "InboxEmail": "",   // İsteğe bağlı: her yeni mesaj buraya da e-postayla iletilir
    "MaxMessagesPerEmailPerHour": 5
  }
}
```

Ortam değişkeniyle örnek: `Site__Contact__Email=iletisim@ornek.com`.

## 8.4 İletişim formu

`POST /api/site/contact` (anonim, **CSRF zorunlu**, `public-forms` hız sınırı – IP başına).

| Alan | Kural |
|---|---|
| `fullName` | Zorunlu, 2–100 karakter |
| `email` | Zorunlu, geçerli e-posta |
| `schoolName` | İsteğe bağlı, en fazla 200 karakter |
| `phone` | İsteğe bağlı; girilirse 05XX XXX XX XX biçimine çevrilir |
| `topic` | `application`, `intro`, `account`, `other` |
| `message` | Zorunlu, 10–2000 karakter, kontrol karakteri yok |
| `kvkkAccepted` | `true` olmalı |
| `submissionKey` | Sayfanın ürettiği GUID |

Yanıt: `200 { submittedAtUtc }`, `400` alan hataları, `429 too_many_messages` (aynı adresten saatte
`MaxMessagesPerEmailPerHour` mesajdan fazlası) ya da `429 too_many_requests` (IP hız sınırı).

Tekrar koruması:

- Aynı `submissionKey` ile gelen istek (çift tıklama, ağ hatasından sonra tekrar) ikinci kayıt oluşturmaz,
  ilk kaydı döndürür (benzersiz indeks + yarış durumunda yeniden okuma).
- Aynı adresten aynı metin (büyük/küçük harf ve boşluk farkı gözetilmez) 24 saat içinde tekrar kaydedilmez.

Mesajlar `site.ContactMessages` tablosunda tutulur. `InboxEmail` tanımlıysa mevcut e-posta altyapısıyla
iletilir; e-posta gönderilemezse mesaj yine kayıtlıdır ve hata loglanır (log mesaj kimliğini içerir,
kişisel veri içermez).

> KVKK: Tablo kişisel veri içerir (ad, e-posta, telefon). Saklama süresi ve silme süreci işletme
> tarafından belirlenmelidir; şu an otomatik silme yoktur.

## 8.5 Veritabanı

Migration: `Modules/Site/Persistence/Migrations/…_InitialSite` – yalnızca yeni `site` şemasını,
`ContactMessages` tablosunu ve indekslerini ekler; mevcut tablolara dokunmaz.

```powershell
dotnet ef database update --project src/SchoolPlatform --context SiteDbContext
```

## 8.6 Gezinme ve mobil menü

- 900 px ve altında bağlantılar, "Giriş" ve "Başvuru yap" gizlenir, **Menü** düğmesi görünür.
- Menü tam ekran bir iletişim kutusudur (`role="dialog"`, `aria-modal`): arkadaki sayfa `inert` yapılır ve
  kaydırılamaz, odak "Kapat" düğmesine gider. Escape ya da Kapat menüyü kapatır ve odağı Menü düğmesine
  geri verir. Bir bölüm bağlantısı (`/#sss`) menüyü kapatır.
- Bulunulan sayfa `aria-current="page"` ile işaretlenir (`wwwroot/js/site.js`).

## 8.7 Testler

| Dosya | Kapsam |
|---|---|
| `Site/ContactTests.cs` | Kayıt + iletme, isteğe bağlı alanlar, CSRF reddi, sunucu doğrulaması, tekrar anahtarı, aynı metin, adres başına sınır, IP hız sınırı |
| `Site/SitePageTests.cs` | Sayfaların anonim açılması, yer tutucu/işaret kalmaması, iletişim bilgilerinin kodlanması, yasal bağlantılar, eski sayfanın kaldırılması |
| `Security/CsrfCoverageTests.cs` | Uygulamadaki **her** POST/PUT/PATCH/DELETE uç noktasının CSRF kontrolü taşıması |
| `Ui/SiteUiTests.cs` | Gerçek tarayıcı (Edge): sayfalar arası gezinme, 1440/1024/768/390 px'de yatay taşma olmaması, mobil menü (klavye, Escape, kaydırma kilidi), menüden tema değiştirme, form hataları, gönderim ve ağ hatası |

Tarayıcı testleri düz `http://127.0.0.1` üzerinde çalıştığı için yalnızca bu test sunucusunda
`Security:RequireSecureCookies=false` kullanılır; bellek içi testler üretim ayarını (Secure, `__Host-`) doğrular.
