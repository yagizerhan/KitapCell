# Üçüncü taraf yazılımlar

KitapCell aşağıdaki açık kaynak bileşenleri kullanır. Her biri kendi lisansıyla dağıtılır; lisans metinleri
paketlerin içinde (`node_modules/<paket>/LICENSE`, NuGet paketlerinin içindeki lisans dosyası) bulunur.

## Web arayüzü

| Bileşen | Sürüm | Lisans | Ne için |
|---|---|---|---|
| [React](https://github.com/facebook/react), React DOM | 19.3 | MIT | Arayüz |
| [TanStack Router](https://github.com/TanStack/router) | 1.170 | MIT | Sayfa yönlendirme |
| [TanStack Query](https://github.com/TanStack/query) | 5.107 | MIT | Sunucu verisi önbelleği |
| [foliate-js](https://github.com/johnfactotum/foliate-js) | 1.0.1 | MIT | EPUB, MOBI/AZW3, FB2, CBZ okuyucu |
| [PDF.js](https://github.com/mozilla/pdf.js) (`pdfjs-dist`) | 6.5 | Apache-2.0 | PDF okuyucu |
| [ZXing](https://github.com/zxing-js/library) (`@zxing/library`) | 0.21.3 | MIT | Fotoğraftan barkod okuma |
| [Lucide](https://github.com/lucide-icons/lucide) (`lucide-react`) | 1.70 | ISC | Simgeler |
| [node-qrcode](https://github.com/soldair/node-qrcode) | 1.5 | MIT | "Ağda paylaş" QR kodu |
| [Inter](https://github.com/rsms/inter), [Literata](https://github.com/googlefonts/literata), [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono) (Fontsource paketleri) | 5.3 | SIL OFL 1.1 | Yazı tipleri (pakete gömülü) |
| [Tailwind CSS](https://github.com/tailwindlabs/tailwindcss) | 4.3 | MIT | Stil (sadece derlemede) |

## Sunucu ve masaüstü

| Bileşen | Sürüm | Lisans | Ne için |
|---|---|---|---|
| [.NET / ASP.NET Core](https://github.com/dotnet/aspnetcore) | 10.0 | MIT | Sunucu çalışma ortamı |
| [Entity Framework Core](https://github.com/dotnet/efcore) (SQLite) | 10.0 | MIT | Veritabanı erişimi |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) | 2.1 | Apache-2.0 | SQLite yerel kütüphanesi |
| [SQLite](https://sqlite.org) | 3.x | Kamu malı | Veritabanı |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | 3.119.1 | MIT | Kapak küçük resimleri |
| [Microsoft WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) | 1.0.3485 | BSD-3-Clause benzeri (Microsoft) | Masaüstü penceresi |

## Dış hizmetler (isteğe bağlı)

Kitap eklerken ISBN ile bilgi ve kapak için [Open Library](https://openlibrary.org) ve
[Google Books](https://books.google.com) sorgulanır. Bu iki hizmet dışında KitapCell internete veri göndermez;
yazı tipleri, simgeler ve okuyucular pakete gömülüdür.
