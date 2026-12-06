# KitapCell

[![CI](https://github.com/yagizerhan/KitapCell/actions/workflows/ci.yml/badge.svg)](https://github.com/yagizerhan/KitapCell/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/yagizerhan/KitapCell?label=s%C3%BCr%C3%BCm)](https://github.com/yagizerhan/KitapCell/releases)
[![License: MIT](https://img.shields.io/badge/lisans-MIT-blue.svg)](LICENSE)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![React 19](https://img.shields.io/badge/React-19-61DAFB)

**Okul, kurum ve ev kütüphaneleri için ücretsiz ve açık kaynak kütüphane uygulaması.**
Basılı kitapların kataloğu ve ödünç masası, e-kitap okuyucu, okuma takibi ve okurların birbirini takip ettiği
bir okuma akışı tek uygulamada. Kendi bilgisayarında ya da sunucunda çalışır; verilerin sende kalır.

- **Ev kütüphanesi:** kitaplarını ve e-kitaplarını topla, okuduklarını puanla, kime ödünç verdiğini unutma,
  Goodreads geçmişini getir, ailene hesap aç.
- **Okul ve kurum kütüphanesi:** barkodlu ödünç masası, üye kartları, ayırtma sırası, gecikme bildirimleri,
  raporlar; öğrenciler kendi telefonundan katalogda arar, ayırtır, okur.

Aynı Wi-Fi'deki herkes tarayıcıdan bağlanır; telefona ayrıca uygulama kurmak gerekmez.

---

## Özellikler

### Katalog
- ISBN ile ekleme: barkod okuyucu ya da **telefon kamerası**; bilgi ve kapak Open Library / Google Books'tan
- ISBN listesiyle toplu ekleme, **e-kitap dosyasından kitap** (EPUB, FB2, PDF ve CBZ dosyalarından ad, yazar, seri, konu ve kapak otomatik okunur)
- **İzlenen klasör:** veri klasöründeki `ice-aktar` klasörüne bırakılan e-kitaplar dakikada bir kataloğa eklenir
- Seri ve sırası, etiketler, kategoriler, yazar sayfaları, toplu düzenleme
- Türkçe harflere duyarsız **FTS5 tam metin arama** ("kurk" → Kürk Mantolu Madonna; açıklamalarda da arar), sıralama, filtreler
- Kopya yönetimi, Code 128 barkod etiketleri, raf sayımı, CSV dışa aktarma
- "Bunu okuyanlar şunları da okudu", aynı yazarın ve serinin diğer kitapları

### E-kitap okuyucu
- **EPUB, PDF, MOBI/AZW3, FB2, CBZ (çizgi roman)** tarayıcıda; kurulum gerekmez
- **Çevrimdışı okuma:** E-kitapları cihaz önbelleğine kaydetme; internetsiz okuyup bağlantı gelince ilerlemeyi eşitleme
- Kaldığın yer cihazlar arasında eşitlenir; **KOReader** ile de (Kobo, Kindle, PocketBook, Android)
- İçindekiler, yer imi, beş renkte vurgu ve not, kitap içinde arama, TDK sözlüğünde bak
- Açık / sepya / koyu tema, yazı tipi, boyut, satır aralığı, kenar boşluğu, sayfa sayfa ya da kaydırarak
- Bütün notlar tek sayfada, Markdown olarak indirilebilir
- **OPDS** kataloğu: KOReader, Moon+ Reader, Thorium gibi uygulamalardan doğrudan indirme

### Okuma takibi
- Okuyacağım / okuyorum / okudum / bıraktım, yarım yıldızlı puan, yorum (gizli ya da sürpriz uyarılı)
- Yeniden okumalar, geçmiş okumaları tarihleriyle girme, basılı kitapta "şu sayfadayım"
- Listeler (herkese açık okuma listeleri dahil), yıllık hedef
- İstatistikler: aylara göre kitap ve sayfa, türler, yazarlar, okuma süresi, okuma serisi takvimi
- **Goodreads / StoryGraph'tan içe aktarma**, Goodreads biçiminde dışa aktarma

### Bildirimler ve okuma akışı
- Bildirim zili: iade yaklaştı, iade geçti, ayırttığın kitap hazır, okuduğun seriden yeni kitap, okumak istediğin kitap rafta
- İsteğe bağlı **harici bildirim kanalları**: SMTP e-posta ve HMAC imzalı Webhook (Discord, Telegram vb.)
- Takip ettiğin okurlar başladı, bitirdi, puan verdi, yorum yazdı; beğeni ve yorumlar
- Her bildirim türü kapatılabilir; herkes kendi etkinliğini gizleyebilir; kütüphane sosyal özellikleri tamamen kapatabilir

### P2P Ortak Kütüphaneler ve Taşınabilir Sosyal Kimlik
- Merkezi sunucu olmadan ortak anahtarlı (`KCP2P-1-…`) topluluk, okul veya arkadaş kütüphane ağları ([mimari ve yol haritası](docs/P2P_ARCHITECTURE.md))
- Yönetici davet kodu üretirken izinleri belirler (katalog, dosya indirme, sosyal paylaşım, kitap ekleme, yönetici) ve kod kriptografik olarak imzalanır
- Ağa katılındığında kitap listesi, yazar/seri bilgileri ve sosyal kayıtlar anında eşitlenir; e-kitap dosyaları isteğe bağlı indirilir veya "Tümünü çevrimdışı tut" ile toplu yedeklenir
- Taşınabilir okur profili (ECDSA P-256 kimliği) cihazda kalır; kullanıcı kitap dosyası paylaşmak zorunda olmadan tüm bağlı ağlarda puan, yorum ve okuma durumuyla görünür
- Aynı Wi-Fi / okul ağındaki KitapCell düğümleri UDP multicast ile sunucusuz birbirini bulur; farklı ev ağları (CGNAT) için **AES-256-GCM uçtan uca şifreli kör WebSocket relay** tüneli ve ücretsiz Cloudflare Worker betiği ([tools/p2p-relay](tools/p2p-relay/README.md)) dahildir

### Özelleştirme
- Ayarlar'dan **kurum logosu** yükleme (menü, giriş ekranı ve yazdırılabilir üye kartlarında görünür) ve **6 vurgu rengi** seçimi

### Ödünç (kurum profili)
- Barkodlu ödünç masası: üye kartı okut, kitapları okut, ver; iade tek okutmayla
- Ödünç sınırı, süre, yenileme, ayırtma sırası, gecikme cezası, ödenmemiş borç eşiği, kayıp kitap ücreti, itibar puanı
- İade tarihi gün sonunda biter; kapalı günler ve tatiller atlanır
- Üyeler, roller ve yetkiler, CSV ile toplu üye, üye kartı yazdırma
- Raporlar, gecikenler listesi (CSV), denetim günlüğü

### Kişisel profil
- Ödünç masası yerine kitap sayfasından "Birine verdim / Geri aldım"
- Aile hesapları

### Bakım ve gizlilik
- Günlük otomatik yedek, tek tıkla yedek ve geri yükleme; güncellemeden önce otomatik yedek
- "Verilerimi indir": kişi hakkında tutulan bütün veriler tek dosyada
- İnternete sadece ISBN ile kitap bilgisi ararken çıkar; yazı tipleri, simgeler ve okuyucular pakete gömülü

---

## Kurulum

### Windows (önerilen)

1. [Sürümler](https://github.com/yagizerhan/KitapCell/releases) sayfasından `KitapCell-<sürüm>-setup.exe` dosyasını indir ve çalıştır.
2. Kurulumda iki seçenek var:
   - **Masaüstü uygulaması** (varsayılan): KitapCell penceresi ve sistem tepsisi simgesi; bilgisayar açıkken çalışır.
   - **Windows servisi**: oturum açılmasa da çalışır; kütüphane bilgisayarı için. Ağa açık kurulur ve güvenlik duvarı kuralı eklenir.
3. İlk açılışta kurulum sihirbazı çıkar: **Kişisel** ya da **Kurum** profilini seç, yönetici hesabını oluştur.

Veriler program klasöründe değil, `%LOCALAPPDATA%\KitapCell` (servis: `%ProgramData%\KitapCell`) klasöründedir.
Kaldırmak verileri silmez; yeni sürümü kurmak güncellemek için yeterlidir.

### Docker (NAS, ev sunucusu, VPS)

```bash
docker compose up -d        # http://<sunucu>:8080, veriler kitapcell-data biriminde
```

`compose.yaml` hazır imajı (`ghcr.io/yagizerhan/kitapcell`) kullanır. Kaynaktan derlemek için dosyadaki `build: .` satırını aç.
İnternete açılacaksa önüne HTTPS veren bir ters vekil (Caddy, nginx, Traefik) koy ve `KitapCell__BehindProxy=true` ayarla.

### Kaynaktan

Gerekenler: .NET 10 SDK ve Node.js 22+.

```bash
cd web && npm ci && npm run build && cd ..
dotnet run -c Release --project server/src/KitapCell.Server --urls http://0.0.0.0:5000
```

---

## İlk adımlar

1. **Kitap ekle:** Katalog → Kitap ekle. ISBN'i yaz, barkod okuyucuyla ya da telefon kamerasıyla okut.
   E-kitapların varsa "E-kitap dosyalarından ekle" ile seç ya da `ice-aktar` klasörüne kopyala.
2. **Kurum profili:** Üyeler → CSV ile içe aktar (okul listesi: ad soyad, numara, sınıf). Her üyeye geçici şifre üretilir,
   üye kartlarını yazdırabilirsin. Ayarlar'dan ödünç süresini, sınırları, kapalı günleri ve tatilleri ayarla.
3. **Kişisel profil:** Kitaplığım → İçe aktar ile Goodreads ya da StoryGraph geçmişini getir.
4. **Ağda paylaş:** Ayarlar → Ağda paylaş. Aynı Wi-Fi'deki telefonlar gösterilen adresle ya da QR kodla bağlanır;
   tarayıcı menüsünden "Ana ekrana ekle" ile uygulama gibi açılır.

### E-kitap uygulamaları

| Ne | Nasıl |
|---|---|
| **OPDS** (KOReader, Moon+ Reader, Thorium…) | Katalog adresi `http://<sunucu>:<port>/opds`; kullanıcı adı e-posta ya da üye no, şifre KitapCell şifren |
| **KOReader ilerleme eşitleme** | Kitaplığım → KOReader eşitleme → "Eşitlemeyi aç". KOReader'da: Araçlar → İlerleme eşitleme → Özel sunucu `http://<sunucu>:<port>/kosync`, kullanıcı adı ve verilen eşitleme şifresi |
| **Goodreads / StoryGraph** | Oradan dışa aktardığın CSV'yi Kitaplığım → İçe aktar ile yükle |

---

## Ayarlar

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| Arayüzden "Ağda paylaş" ve port | `127.0.0.1:5000` | Veri klasöründeki `server.json`; aşağıdaki `Urls` verilmişse yok sayılır |
| `Urls` / `ASPNETCORE_URLS` / `--urls` | — | Dinlenen adresi dışarıdan sabitler (Docker, servis) |
| `KitapCell__DataDir` | Windows: `%LOCALAPPDATA%\KitapCell`, Docker: `/data` | Veri klasörü |
| `KitapCell__BehindProxy` | `false` | Ters vekil arkasında `X-Forwarded-*` başlıklarına güven |
| `KitapCell__TrustedProxies` | `—` | Güvenilen ters vekil IP adresleri (`KitapCell__TrustedProxies__0=172.18.0.2`) |
| `KitapCell__TrustedNetworks` | `—` | Güvenilen ters vekil CIDR ağları (`KitapCell__TrustedNetworks__0=172.16.0.0/12`) |
| `KitapCell__EnableOpenApi` | `false` | Production ortamında `/openapi/v1.json` çıktısını aç |

Veri klasöründe: `kitapcell.db` (veritabanı), `covers/`, `files/` (e-kitaplar), `branding/` (logo), `backups/`, `ice-aktar/` (izlenen klasör), `keys/` (oturum anahtarları).

## Yedekleme ve güncelleme

- Her gün otomatik yedek alınır, son 7'si saklanır (Ayarlar → Yedekleme). Yedekleri arada bir başka bir diske kopyala.
- Geri yükleme: Ayarlar → Yedekleme → yedek dosyasını seç; sunucu yeniden başlarken uygulanır, önceki hâli ayrıca saklanır.
- Güncelleme: yeni sürümü kur (Windows) ya da `docker compose pull && docker compose up -d`. Veritabanı kendiliğinden
  yükseltilir; önce otomatik yedek alınır.

## Gizlilik

KitapCell kişisel veriyi (üyeler, okuma geçmişi, notlar) sadece kendi veri klasöründe tutar ve hiçbir yere göndermez.
Dışarıya giden tek istek, kitap eklerken ISBN ile Open Library / Google Books sorgusudur (sadece ISBN gider).
Okurlar etkinliklerini gizleyebilir, bildirimleri kapatabilir ve bütün verilerini indirebilir.
Okulda kullanılacaksa öğrencilerin okuma etkinliğinin görünürlüğünü Ayarlar → Sosyal'den belirle.

## Güvenlik

Bkz. [SECURITY.md](SECURITY.md). Özetle: varsayılan şifre yok, geçici şifreler ilk girişte değiştirilir, CSRF ve CSP korumaları,
girişte hız sınırı, rol ya da şifre değişince oturumlar düşer, önemli işlemler denetim günlüğünde. İnternete açarken HTTPS kullan.

---

## Geliştirme

```
server/
  src/KitapCell.Domain          varlıklar (eser, baskı, kopya, ödünç, ayırtma, üye, okuma, etkinlik…)
  src/KitapCell.Application     iş kuralları (ödünç, ayırtma, okuma takibi, içe aktarma, bildirim, akış)
  src/KitapCell.Infrastructure  EF Core + SQLite, veri klasörü, yedekleme, kapaklar, e-kitap bilgisi, izlenen klasör
  src/KitapCell.Server          ASP.NET Core API + OPDS + KOReader eşitleme + web arayüzünü sunar
  src/KitapCell.Desktop         masaüstü kabuğu: WebView2 penceresi + tepsi, sunucuyu alt süreç olarak çalıştırır
  tests/KitapCell.Tests         xUnit (birim ve uçtan uca API testleri)
web/                            React + TypeScript + Vite + Tailwind (Vitest)
build/                          yayın betiği, simge üretici
installer/                      Inno Setup kurulum betiği
```

```bash
dotnet run --project server/src/KitapCell.Server   # http://127.0.0.1:5000, örnek veriyle (Development)
cd web && npm install && npm run dev               # http://127.0.0.1:5173, API'yi 5000'e yönlendirir
dotnet test                                        # sunucu testleri
cd web && npx tsc -b && npm run lint && npm test   # web denetimleri
```

Paketleme:

```powershell
./build/publish.ps1 -Version 1.2.0                 # publish/win-x64: KitapCell.exe + KitapCell.Server.exe (self-contained)
iscc /DAppVersion=1.2.0 installer/KitapCell.iss    # publish/KitapCell-1.2.0-setup.exe (Inno Setup 6)
docker build -t kitapcell .                        # sunucu imajı
```

`v*` etiketi gönderilince GitHub Actions Windows kurulum dosyasını sürüme ekler ve Docker imajını yayınlar.
Katkı için [CONTRIBUTING.md](CONTRIBUTING.md), değişiklikler için [CHANGELOG.md](CHANGELOG.md).

## Lisans

[MIT](LICENSE). Kullanılan açık kaynak bileşenler: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

KitapCell, bitirme projesi olarak yazılan [KitapCell v1](https://github.com/yagizerhan/KitapCell-v1)'in sıfırdan yeniden yazımıdır.

---

## In English

KitapCell is a free, open-source (MIT) library app for homes, schools and small institutions: a catalog with ISBN and
e-book import plus SQLite FTS5 full-text search, a barcode circulation desk with holds and overdue notices, an in-browser
reader for EPUB, PDF, MOBI/AZW3, FB2 and CBZ with highlights, notes and offline caching, KOReader progress sync and OPDS,
reading tracking with Goodreads/StoryGraph import, a social reading feed, and serverless P2P shared libraries with
AES-256-GCM E2EE relay for CGNAT traversal. It runs on your own computer (Windows installer) or server (Docker),
keeps all data local, and is used from any browser on the local network. The user interface is in Turkish.
