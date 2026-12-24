# 5. Git Dal (Branch) İş Akışı

## 5.1 Kalıcı dallar

| Dal | Amaç |
|---|---|
| `main` | Kararlı temel. Yalnızca test edilmiş, sürüme hazır kod. Doğrudan commit yapılmaz. |
| `develop` | Ana entegrasyon dalı. Tüm geliştirme buradan dallanır ve buraya birleşir. |

## 5.2 Geçici dallar (ilgili görev başladığında oluşturulur)

| Önek | Kaynak → Hedef | Örnek |
|---|---|---|
| `feature/` | `develop` → `develop` | `feature/okul-yonetimi` |
| `fix/` | `develop` → `develop` | `fix/saglik-kontrolu-zaman-asimi` |
| `release/` | `develop` → `main` + `develop` | `release/0.1.0` |
| `hotfix/` | `main` → `main` + `develop` | `hotfix/0.1.1` |

### Depo başlangıcı ve mevcut dallar

Git deposu, proje **Faz 2 sonundayken** yerel olarak oluşturuldu. Faz 0 ve Faz 1'in ayrı anlık görüntüleri mevcut dosyalardan güvenilir biçimde yeniden üretilemedi (ortak dosyalar, kimlik doğrulama modülü ve testler Faz 2 sırasında değiştirilmişti). Bu nedenle geçmiş uydurulmadı: tüm projeyi (Faz 0 altyapısı + Faz 1 kimlik doğrulama + Faz 2 okul yönetimi) içeren **tek bir içe aktarma commit'i** yapıldı ve başlangıçtaki dört dalın tamamı bu commit'ten başlar.

| Dal | Başlangıç noktası | Not |
|---|---|---|
| `main` | Faz 0–2 içe aktarma commit'i | Faz 0 temeli değil; kayıt altına alınan ilk kararlı durum |
| `develop` | Faz 0–2 içe aktarma commit'i | Aktif entegrasyon dalı |
| `feature/authentication` | Faz 0–2 içe aktarma commit'i | Kimlik doğrulama ile ilgili sonraki çalışmalar için |
| `feature/school-management` | Faz 0–2 içe aktarma commit'i | Okul yönetimi ile ilgili sonraki çalışmalar için |

Bu dallar ilk commit'te birbirinin aynısıdır; fazların ayrı geçmişini **temsil etmez**. Farklılaşmaları, bundan sonraki commit'lerle başlar.

## 5.3 Temel komutlar

```powershell
git branch -a                 # dalları listele (* = aktif dal)
git status                    # aktif dal ve değişiklikler

git switch develop            # develop'a geç
git switch main               # main'e geç

# Yeni özellik dalı (görev başladığında)
git switch develop
git switch -c feature/<kisa-aciklama>

# Özelliği develop'a birleştirme
git switch develop
git merge --no-ff feature/<kisa-aciklama>
git branch -d feature/<kisa-aciklama>

# Sürüm: develop'u main'e taşıma
git switch main
git merge --no-ff develop
git tag -a v0.1.0 -m "Sürüm 0.1.0"
```

> Dal değiştirmeden önce değişikliklerinizi commit edin veya `git stash` ile saklayın.

## 5.4 Commit mesajları

Kısa, emir kipinde ve anlamlı; tercihen [Conventional Commits](https://www.conventionalcommits.org/) biçiminde:

```text
feat(okullar): okul oluşturma uç noktası ekle
fix(saglik): veritabanı kontrolünde zaman aşımını düzelt
chore: Tailwind sürümünü yükselt
docs: MSSQL kurulum adımlarını güncelle
```

## 5.5 Uzak depo ve CI

Uzak depo: <https://github.com/cgesgin/Dersium>. `main` korumalıdır. Değişiklikler `feature/` dalından `develop`'a pull request ile gider:

```powershell
git push -u origin feature/<kisa-aciklama>
gh pr create --base develop
```

`.github/workflows/ci.yml` her pull request'te ve `develop`/`main` push'larında çözümü Release'te derler ve tüm testleri geçici bir SQL Server ile çalıştırır. Birleştirmeden önce CI yeşil olmalıdır. Bunu zorunlu kılmak için depo yöneticisi `develop` dal korumasında "Derleme ve testler" denetimini gerekli yapmalıdır.

## 5.6 Git'e eklenmeyenler

`.gitignore` şunları dışarıda tutar: `bin/`, `obj/`, `.vs/`, `appsettings.Local.json`, `.env*`, üretilen `wwwroot/css/app.css` ve `tools/bin/` (indirilen Tailwind CLI).
