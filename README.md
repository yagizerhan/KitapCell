# KitapCell

Okul, kurum ve ev kütüphaneleri için kütüphane yönetimi: fiziksel kitaplar (kopya, barkod, ödünç, iade),
e-kitaplar (PDF/EPUB okuma, kaldığın yerden devam) ve aynı ağdaki herkese tarayıcıdan erişim.

> Durum: **erken geliştirme (0.1.0)**. Bu depo, bitirme projesi olarak yazılan
> [KitapCell v1](https://github.com/yagizerhan/KitapCell)'in sıfırdan yeniden yazımıdır.

## Mimari

Tek bir sunucu çekirdeği, üç çalışma biçimi:

| Biçim | Ne için |
|---|---|
| Masaüstü uygulaması | Kişisel kullanım, tek bilgisayar; "Ağda paylaş" ile aynı Wi-Fi'deki cihazlara açılır *(yakında)* |
| Windows servisi | Kütüphane bilgisayarı; oturum açılmasa da çalışır |
| Docker | NAS, VPS veya ev sunucusu |

```
server/
  src/KitapCell.Domain          varlıklar (eser, baskı, kopya, ödünç, üye…)
  src/KitapCell.Application     iş kuralları (ödünç/iade, ceza, itibar puanı)
  src/KitapCell.Infrastructure  EF Core + SQLite, veri klasörü, ayarlar
  src/KitapCell.Server          ASP.NET Core API + web arayüzünü sunar
  tests/KitapCell.Tests
web/                            React + TypeScript + Vite + Tailwind
```

Bütün veriler (veritabanı, kapaklar, e-kitaplar, anahtarlar, yedekler) tek bir **veri klasöründe** durur;
program klasörüne hiçbir şey yazılmaz.

## Geliştirme

Gerekenler: .NET 10 SDK, Node.js 22+.

```bash
# API (http://127.0.0.1:5000), örnek kitaplarla; veri ./.data klasöründe
dotnet run --project server/src/KitapCell.Server

# Web arayüzü (http://127.0.0.1:5173), API isteklerini 5000'e yönlendirir
cd web && npm install && npm run dev
```

İlk açılışta kurulum sihirbazı çıkar: profil (kişisel / kurum) seçilir ve yönetici hesabı oluşturulur.
Varsayılan bir yönetici şifresi yoktur.

```bash
dotnet test                       # sunucu testleri
cd web && npm run build           # web arayüzünü sunucunun wwwroot klasörüne derler
```

## Sunucuda çalıştırma

```bash
docker compose up -d              # http://<sunucu>:8080, veriler kitapcell-data biriminde
```

İnternete açılacaksa önüne HTTPS veren bir ters vekil koyun ve `KitapCell__BehindProxy=true` ayarlayın.

## Ayarlar

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `Urls` | `http://127.0.0.1:5000` | Dinlenen adres. Ağa açmak için `http://0.0.0.0:5000` |
| `KitapCell__DataDir` | Windows: `%LOCALAPPDATA%\KitapCell` (servis: `%ProgramData%\KitapCell`), Docker: `/data` | Veri klasörü |
| `KitapCell__BehindProxy` | `false` | Ters vekil arkasında `X-Forwarded-*` başlıklarına güven |
