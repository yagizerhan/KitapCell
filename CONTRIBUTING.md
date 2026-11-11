# Katkı

Hata bildirimi, öneri ve kod katkısı memnuniyetle karşılanır.

## Hata bildirirken

- KitapCell sürümü (Ayarlar sayfasının altında ya da `GET /health`), çalışma biçimi (masaüstü, Windows servisi, Docker)
- Ne yaptığın, ne beklediğin, ne oldu; mümkünse ekran görüntüsü
- Sunucu günlüğündeki hata satırları. **Günlükleri paylaşmadan önce üye adlarını ve e-postaları sil.**

Güvenlik açıklarını herkese açık hata kaydı olarak değil, [SECURITY.md](SECURITY.md)'deki yolla bildir.

## Geliştirme ortamı

Gerekenler: .NET 10 SDK, Node.js 22+.

```bash
dotnet run --project server/src/KitapCell.Server   # http://127.0.0.1:5000, örnek veriyle
cd web && npm install && npm run dev               # http://127.0.0.1:5173, API'yi 5000'e yönlendirir
```

## Değişiklik göndermeden önce

```bash
dotnet test                         # sunucu testleri
cd web && npx tsc -b && npm run lint && npm test
```

- İş kuralları `server/src/KitapCell.Application` içinde ve test edilir; uç noktalar ince kalır.
- Veritabanı değişikliği için migration: `dotnet ef migrations add Ad --project server/src/KitapCell.Infrastructure --output-dir Data/Migrations`.
  Var olan veriyi dönüştürmek gerekiyorsa migration'a SQL ekle ve yükseltmeyi eski bir veritabanında dene.
- Arayüz metinleri Türkçedir; kullanıcıya görünen her metin sade ve anlaşılır olmalı.
- Yeni bir dış bağımlılık eklemeden önce lisansına bak (MIT, Apache-2.0, BSD, ISC, OFL uygundur) ve
  [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)'ye ekle.
- Kişisel veri (üye adı, okuma geçmişi) internete gönderilmez; yeni bir dış hizmet eklenecekse README'deki gizlilik bölümüne yaz.

## Lisans

Gönderdiğin katkılar projenin [MIT lisansıyla](LICENSE) dağıtılır.
