# KitapCell

Okul, kurum ve ev kütüphaneleri için kütüphane yönetimi: fiziksel kitaplar (kopya, barkod, ödünç, iade, ayırtma),
e-kitaplar (PDF/EPUB okuma, kaldığın yerden devam, OPDS) ve aynı ağdaki herkese tarayıcıdan erişim.

> Durum: **0.2.0, geliştirme sürümü**. Bu depo, bitirme projesi olarak yazılan
> [KitapCell v1](https://github.com/yagizerhan/KitapCell)'in sıfırdan yeniden yazımıdır.

## Neler var

| | Kurum profili | Kişisel profil |
|---|---|---|
| Katalog, ISBN ile ekleme (Open Library → Google Books), kapak, Türkçe arama | ✓ | ✓ |
| Kopya yönetimi, barkod etiketi yazdırma (Code 128) | ✓ | ✓ |
| Seri, etiket, yazar sayfası, toplu düzenleme, "bunu okuyanlar şunları da okudu" | ✓ | ✓ |
| E-kitap okuyucu (EPUB, PDF, MOBI/AZW3, FB2, CBZ), cihazlar arası "kaldığın yer", OPDS, KOReader eşitleme | ✓ | ✓ |
| E-kitap dosyasından kitap (ad, yazar, seri, konu, kapak dosyanın içinden), izlenen `ice-aktar` klasörü | ✓ | ✓ |
| Bildirim zili, okuma akışı, takip, beğeni ve yorum, okur profilleri | ✓ | ✓ |
| Okuyucuda içindekiler, yer imi, renkli vurgu ve not, kitap içinde arama, yazı tipi/satır aralığı/kenar/kaydırma | ✓ | ✓ |
| Okuma durumu, yarım yıldızlı puan, yorum (gizli / sürpriz bozan), yeniden okuma, elle tarih, sayfa ilerlemesi | ✓ | ✓ |
| Listeler (herkese açık okuma listeleri), yıllık hedef, okuma istatistikleri ve okuma serisi | ✓ | ✓ |
| Goodreads / StoryGraph içe aktarma, Goodreads biçiminde dışa aktarma, notları Markdown indirme | ✓ | ✓ |
| Ödünç masası (barkod okuyucu), iade, gecikme cezası, kayıp kitap, itibar puanı | ✓ | — |
| Gün sonunda biten iade tarihi, kapalı günler ve tatiller, borç eşiği, ayrı ayırtma sınırı | ✓ | — |
| Ayırtma sırası, yenileme, üyenin kendi sayfası | ✓ | — |
| Üyeler, roller, CSV ile toplu ekleme, üye kartı yazdırma | ✓ | aile hesapları |
| "Kime verdim" (hesabı olmayan birine ödünç) | — | ✓ |
| Raporlar, gecikenler CSV, denetim günlüğü | ✓ | ✓ |
| Yedekleme / geri yükleme (günlük otomatik), ağda paylaş + QR | ✓ | ✓ |

## Mimari

Tek bir sunucu çekirdeği, üç çalışma biçimi:

| Biçim | Ne için | Nasıl |
|---|---|---|
| Masaüstü uygulaması | Kişisel kullanım, tek bilgisayar; "Ağda paylaş" ile aynı Wi-Fi'deki cihazlar | `KitapCell.exe` (tepsi + pencere), kurulumla gelir |
| Windows servisi | Kütüphane bilgisayarı; oturum açılmasa da çalışır | Kurulumda "Windows servisi olarak kur" |
| Docker | NAS, VPS, ev sunucusu | `docker compose up -d` |

```
server/
  src/KitapCell.Domain          varlıklar (eser, baskı, kopya, ödünç, ayırtma, üye…)
  src/KitapCell.Application     iş kuralları (ödünç/iade, ayırtma, yenileme, ceza, itibar, kitaplık)
  src/KitapCell.Infrastructure  EF Core + SQLite, veri klasörü, yedekleme, meta veri sağlayıcıları
  src/KitapCell.Server          ASP.NET Core API + OPDS + web arayüzünü sunar
  src/KitapCell.Desktop         masaüstü kabuğu: WebView2 penceresi + tepsi, sunucuyu alt süreç olarak çalıştırır
  tests/KitapCell.Tests         xUnit
web/                            React + TypeScript + Vite + Tailwind (Vitest)
build/                          yayın betiği, simge üretici
installer/                      Inno Setup kurulum betiği
```

Bütün veriler (veritabanı, kapaklar, e-kitaplar, anahtarlar, yedekler) tek bir **veri klasöründe** durur
(veri klasöründeki `ice-aktar` klasörüne konan e-kitaplar dakikada bir kataloğa eklenir);
program klasörüne hiçbir şey yazılmaz, kaldırma veriyi silmez.

## Geliştirme

Gerekenler: .NET 10 SDK, Node.js 22+.

```bash
# API + derlenmiş arayüz (http://127.0.0.1:5000), örnek kitaplarla; veri ./.data klasöründe
dotnet run --project server/src/KitapCell.Server

# Arayüz geliştirme (http://127.0.0.1:5173), API isteklerini 5000'e yönlendirir
cd web && npm install && npm run dev
```

İlk açılışta kurulum sihirbazı çıkar: profil (kişisel / kurum) seçilir ve yönetici hesabı oluşturulur.
Varsayılan bir yönetici şifresi yoktur.

```bash
dotnet test                       # sunucu testleri
cd web && npm test                # web testleri
cd web && npm run build           # web arayüzünü sunucunun wwwroot klasörüne derler
dotnet ef migrations add Ad --project server/src/KitapCell.Infrastructure --output-dir Data/Migrations
```

## Paketleme

```powershell
./build/publish.ps1 -Version 0.2.0                 # publish/win-x64: KitapCell.exe + KitapCell.Server.exe (self-contained)
iscc /DAppVersion=0.2.0 installer/KitapCell.iss    # publish/KitapCell-0.2.0-setup.exe (Inno Setup 6)
docker build -t kitapcell .                        # sunucu imajı
```

`v*` etiketi gönderilince GitHub Actions kurulum dosyasını derleyip sürüme ekler (`.github/workflows/ci.yml`).

## Sunucuda çalıştırma

```bash
docker compose up -d              # http://<sunucu>:8080, veriler kitapcell-data biriminde
```

İnternete açılacaksa önüne HTTPS veren bir ters vekil koyun ve `KitapCell__BehindProxy=true` ayarlayın.

## E-kitap uygulamaları (OPDS)

KOReader, Moon+ Reader, Thorium gibi uygulamalara katalog adresi olarak `http://<sunucu>:<port>/opds` ekleyin;
kullanıcı adı e-posta veya üye numarası, şifre KitapCell şifresi. Ayarlar'da misafir okuma açıksa giriş gerekmez.

## Ayarlar

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `server.json` (veri klasörü) | `127.0.0.1:5000` | Arayüzden "Ağda paylaş" ve port. Aşağıdaki `Urls` verilmişse yok sayılır |
| `Urls` / `ASPNETCORE_URLS` / `--urls` | — | Dinlenen adresi dışarıdan sabitler (Docker, servis) |
| `KitapCell__DataDir` | Windows: `%LOCALAPPDATA%\KitapCell` (servis: `%ProgramData%\KitapCell`), Docker: `/data` | Veri klasörü |
| `KitapCell__BehindProxy` | `false` | Ters vekil arkasında `X-Forwarded-*` başlıklarına güven |

## Güvenlik

- Varsayılan şifre yok; üyelere rastgele geçici şifre, ilk girişte değiştirme zorunlu
- Rol/şifre değişince oturumlar düşer (güvenlik damgası); girişte hız sınırı
- Çerez SameSite=Lax + değiştiren isteklerde `X-KitapCell` başlığı (CSRF); CSP ve diğer güvenlik başlıkları
- Kapak indirme sadece bilinen kapak sunucularından (SSRF); yüklenen dosyanın türü içeriğinden anlaşılır
- Önemli işlemler ve hatalı girişler denetim günlüğünde; yedeklerde oturum anahtarları yoktur
