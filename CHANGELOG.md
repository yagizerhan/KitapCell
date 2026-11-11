# Değişiklik günlüğü

Sürümler [Anlamsal Sürümleme](https://semver.org/lang/tr/) izler. Veritabanı geçişleri açılışta kendiliğinden uygulanır;
şema değişen her güncellemeden önce otomatik yedek alınır (`backups/*-pre-update.zip`).

## [1.0.0] — 2026-11-12

İlk kararlı sürüm. 0.2.0'dan yükseltme kendiliğinden yapılır (puanlar yarım yıldız birimine çevrilir,
var olan okuma durumlarından okuma kayıtları oluşturulur).

### Okuyucu
- İçindekiler, yer imi, beş renkte vurgu ve not, kitap içinde arama
- Yazı tipi, satır aralığı, kenar boşluğu, iki yana yaslama, sayfalı / kaydırmalı düzen, geniş ekranda iki sütun, tam ekran
- MOBI/AZW3, FB2, FB2.ZIP ve çizgi roman (CBZ) okuma
- Seçili metni kopyalama, TDK sözlüğünde arama; Notlarım sayfası ve Markdown olarak indirme
- KOReader ilerleme eşitleme (`/kosync`, ayrı eşitleme şifresiyle)

### Okuma takibi ve sosyal
- Yarım yıldızlı puan, yeniden okuma, geçmiş okumaları elle girme, basılı kitapta sayfa ilerlemesi
- Listeler (herkese açık okuma listeleri), istatistikler, okuma süresi ve okuma serisi
- Goodreads / StoryGraph CSV'sinden içe aktarma, Goodreads biçiminde dışa aktarma
- Bildirim zili: iade yaklaştı/geçti, ayırtma hazır, ceza; takip edilenlerin etkinlikleri; beğeni, yorum;
  okunan seriden / sevilen yazardan yeni kitap; okumak istenen kitap rafa döndü
- Okuma akışı, okur profilleri, takip, beğeni ve yorum; yorum gizliliği ve sürpriz uyarısı
- Her bildirim türü kapatılabilir, etkinlik gizlenebilir; kütüphane sosyal özellikleri tamamen kapatabilir
- "Verilerimi indir": kişi hakkında tutulan bütün veriler tek JSON dosyasında

### Katalog
- Seri ve sırası, etiketler, yazar sayfası, toplu düzenleme, "bunu okuyanlar şunları da okudu"
- E-kitap dosyasından kitap: ad, yazar, seri, konu ve kapak dosyanın içinden okunur
- İzlenen klasör: veri klasöründeki `ice-aktar` klasörüne konan e-kitaplar dakikada bir eklenir
- Telefon kamerasıyla ISBN okutma (fotoğraftan; yerel ağda http'de de çalışır)
- Boş kütüphanede ilk adımlar kartı

### Ödünç
- İade tarihi yerel saatle gün sonunda biter; kapalı günler ve tatiller atlanır
- Kapatılmış hesaba ödünç ve ayırtma verilmez; ödenmemiş ceza eşiği; ayrı ayırtma sınırı
- Kayıp kitap akışı ve kayıp ücreti
- Rafa dönen ya da yeni eklenen kopya bekleyen ayırtmaya ayrılır
- Aynı barkodun iki kez okutulması sınırı şişirmez; çok kısa ödünç itibar puanı kazandırmaz

### Performans (20 bin kitap, 60 bin ödünçle ölçüldü)
- Eşzamanlı istekler yaklaşık 30 kat hızlandı (SQLite paylaşılan önbellek kaldırıldı)
- Katalog, akış, kitaplık ve istatistik sayfaları 5–10 kat hızlandı; yıllık rapor 1,5 sn → 0,3 sn
- Kapak küçük resimleri; arayüz dosyaları önbellekte ve sıkıştırılmış; ikincil sayfalar gerektiğinde yüklenir
- Uygulama kabuğu çevrimdışı açılır (service worker)

### Güvenlik
- Dev boyutlu görsellerle bellek tüketme saldırısına karşı koruma
- E-kitap bilgisi okunurken XML dış varlıkları kapalı, zip girdileri boyut sınırlı

## [0.2.0] — 2026-11-08

- Okuyucu (PDF.js, foliate-js), ayarlar, raporlar, yedekleme / geri yükleme
- Ayırtma ve yenileme, denetim günlüğü, CSRF ve CSP korumaları
- CSV ile toplu üye, üye kartı, kişisel kitaplık, OPDS, ağda paylaş
- Masaüstü kabuğu (WebView2 + tepsi), Windows kurulum betiği, Docker, GitHub Actions

## [0.1.0] — 2026-11-08

- KitapCell v1'in sıfırdan yeniden yazımı: ASP.NET Core + React, katmanlı mimari
- Katalog, ISBN ile ekleme, ödünç masası, üyeler, Türkçe arama
