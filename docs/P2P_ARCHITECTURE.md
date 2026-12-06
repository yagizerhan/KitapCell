# KitapCell P2P Ortak Kütüphaneler ve Taşınabilir Sosyal Kimlik Mimarisi

> **Amaç:** Bu belge, KitapCell v2 için tasarlanan **merkezi sunucusuz, sıfır maliyetli, ortak anahtarlı (P2P) kütüphane paylaşımı ve taşınabilir sosyal kimlik** mimarisinin hedeflerini, tasarım kararlarını ve uygulama durumunu kaydeder. Sonraki çalışmalarda geliştiricilerin ve yapay zekâ ajanlarının bağlamı eksiksiz devralması için yaşayan referans olarak güncel tutulur.

---

## 1. Temel İlkeler ve Hedefler

1. **Sıfır Merkezi Sunucu, Sıfır Maliyet:** Geliştiriciye bağlı bir SaaS/veritabanı sunucusu yoktur. Her KitapCell örneği (ev bilgisayarı, okul bilgisayarı, Docker/NAS) bağımsız bir düğümdür (*node*).
2. **Ortak Anahtarlı Topluluk / Okul / Arkadaş Ağları (Shared Spaces):** Bir yönetici yeni bir ortak kütüphane ağı (*Space*) oluşturur ve izinleri tanımlı davet kodları (`KCP2P-1-...`) üretir. Aynı ağa katılan tüm eşler (*peers*) aralarında doğrudan senkronize olur; bir üye çevrimdışı olsa bile diğer çevrimiçi eşler veri ve dosya aktarımını sürdürür.
3. **Önce Meta Veri, Dosyalar İsteğe Bağlı (Eager Metadata + Lazy Blobs):**
   - Ağa katılındığı anda kitap listesi, yazar/açıklama/seri/ISBN bilgileri, dosya boyutu ve sosyal kayıtlar yerel SQLite veritabanına eşitlenir; çevrimdışıyken bile anında aranır.
   - E-kitap dosyaları (EPUB, PDF, CBZ, FB2, MOBI) varsayılan olarak **otomatik indirilmez**. Kullanıcı okumak istediğinde tek tıkla SHA-256 doğrulamalı olarak eşlerden çekilir.
   - İsteyen kullanıcılar (ör. okulun ana bilgisayarı veya arşivciler) **"Tüm kitapları çevrimdışı tut / Hepsini indir"** seçeneğini açarak ağın kalıcı yedeği (*seed*) olabilir.
4. **Taşınabilir Sosyal Kimlik (Dosya Paylaşma Zorunluluğu Olmadan):**
   - Kullanıcının kriptografik profili (ECDSA P-256 anahtar çifti, görünen ad, biyografi, parmak izi) kendi cihazında kalır.
   - Katıldığı her ortak kütüphanede sanki orada hesabı varmış gibi profili ve okuma kayıtları (kitap adı, yazar, okuma durumu, yarım yıldızlı puan, yorum, sürpriz uyarısı) otomatik senkronize edilir.
   - Kullanıcı hiçbir e-kitap dosyası paylaşmak zorunda değildir; yalnızca kitap ilişkisi ve sosyal yorumlarıyla ağda yer alabilir.
5. **Yönetici Kontrollü İzinler:**
   - Kütüphaneyi oluşturan yönetici, davet kodunu üretirken izinleri belirler ve kod yönetici özel anahtarıyla kriptografik olarak imzalanır (değiştirilemez):
     - `ViewCatalog`: Kataloğu ve kitap bilgilerini görme
     - `DownloadFiles`: E-kitap dosyalarını eşlerden indirebilme
     - `PostSocial`: Kendi okuma durumu, puan ve yorumlarını ağda paylaşma
     - `ManageBooks`: Ağa kitap ekleme/güncelleme/kaldırma
     - `Admin`: Yeni davet kodu üretme, iptal etme, izin yönetimi

---

## 2. Kriptografi ve Güvenlik Modeli

- **Taşınabilir Kullanıcı Kimliği:** Her yerel kullanıcı için cihazda bir kez üretilen ECDSA P-256 anahtar çifti (`UserP2pProfile`). Özel anahtar ASP.NET Core Data Protection ile şifreli saklanır ve cihazdan asla çıkmaz. Sosyal kayıtlar bu anahtarla imzalanır.
- **Ortak Alan (Space) Kimliği ve Gizlilik:**
  - `SpaceKey`: Yönetici ECDSA P-256 açık anahtarı (Base64url).
  - `SpaceSecret`: 32 baytlık rastgele alan sırrı (yalnızca davet koduna sahip üyeler bilir).
  - `TopicHash`: `SHA-256("kitapcell-p2p-topic:" + SpaceSecret)` — yerel ağ keşfinde ve uç nokta yönlendirmesinde kullanılır; alan sırrını dışarıya sızdırmaz.
- **İmzalı Davet Kodu (`KCP2P-1-<base64url>`):**
  - İçerik: `SpaceKey`, `SpaceSecret`, `SpaceName`, `Permissions`, `IssuedAt`, `ExpiresAt`, `BootstrapPeers[]`, `AdminSignature`.
  - Katılan düğüm `AdminSignature` alanını `SpaceKey` ile doğrular; yetkisiz izin yükseltmesi kriptografik olarak engellenir.
- **Eşler Arası İstek Doğrulaması (`/p2p/v1/...`):**
  - Her eş isteği `X-KC-Timestamp`, `X-KC-Grant` (imzalı yetki belgesi) ve `X-KC-Auth` (`HMAC-SHA256(SpaceSecret, method + path + timestamp + grant)`) başlıklarını taşır.
  - Zaman damgası ±5 dakika penceresiyle yeniden oynatma (*replay*) saldırılarını önler.
  - Sunucu tarafı `Grant` içindeki `Permissions` bayraklarını kontrol eder (`DownloadFiles` yoksa blob isteği `403` döner).

---

## 3. Taşıyıcı (Transport) Katmanı ve CGNAT Aşma

Taşıyıcı katmanı senkronizasyon protokolünden soyutlanmıştır ve 3 katmanlı otomatik bağlantı kullanır:

1. **LAN Otomatik Keşif (Sunucusuz):** Aynı Wi-Fi / okul ağındaki KitapCell düğümleri UDP multicast (`239.255.75.67:47567`) üzerinden yalnızca `TopicHash` ve dinleme portunu yayınlayarak sıfır ayarla buluşur.
2. **Doğrudan HTTP + PEX + STUN (`NatTraversalService`):** LAN IP, VPN/Tailscale veya port yönlendirmeli düğümler doğrudan `/p2p/v1/...` üzerinden konuşur.
3. **CGNAT Aşma — Kör E2EE WebSocket Relay Tüneli (`P2pRelayHub` + `P2pRelayManager`):**
   - İki ev kullanıcısı da katı CGNAT arkasındaysa, her iki düğüm de giden (*outbound*) WebSocket bağlantısıyla davet koduna gömülü kör relay adresine bağlanır.
   - Tüm senkronizasyon, kapak küçük resmi ve parçalı e-kitap aktarımları `SpaceSecret` ile **AES-256-GCM** uçtan uca şifrelenir; relay hiçbir içeriği okuyamaz ve saklamaz.
   - Her erişilebilir KitapCell sunucusu `/p2p/v1/relay/{topicHash}` ucunu yerleşik olarak sunar; ayrıca `tools/p2p-relay/` klasöründe Cloudflare Workers ücretsiz katmanında 1 dakikada kurulabilen bağımsız relay betiği yer alır.

## 4. Uygulama Durumu

- [x] Mimari tasarım ve dokümantasyon (`docs/P2P_ARCHITECTURE.md`)
- [x] Domain varlıkları (`UserP2pProfile`, `SharedSpace`, `SpaceInvite`, `SpacePeer`, `SharedSpaceBook`, `SharedSpaceMember`, `SharedSpaceSocialEntry`) ve SQLite EF Core geçişleri (`P2pSharedLibraries`, `P2pCoversAndRelay`)
- [x] Kriptografi (`P2pCrypto` — ECDSA P-256, HMAC-SHA256, AES-256-GCM), senkronizasyon motoru (`P2pSyncService`), LAN UDP keşif servisi (`LanDiscoveryService`) ve arka plan eşitleyici (`P2pBackgroundSyncService`)
- [x] CGNAT aşma: Kör E2EE WebSocket relay merkezi (`P2pRelayHub`), giden tünel istemcisi (`P2pRelayManager`), STUN (`NatTraversalService`) ve ücretsiz Cloudflare Worker relay (`tools/p2p-relay/`)
- [x] İsteğe bağlı kapak küçük resmi eşitleme (320px JPEG, SHA-256 doğrulamalı; davet koduna katılırken kullanıcı tarafından açılıp kapatılabilir)
- [x] Yönetim API'si (`/api/v1/p2p/...`) ve eşler arası protokol (`/p2p/v1/...`)
- [x] Web arayüzü (`/aglar` — Ortak Ağlar sayfası, taşınabilir profil, davet kodu & izin yönetimi, kapak küçük resimleri, CGNAT tünel durumu, isteğe bağlı/toplu indirme, sosyal akış)
- [x] Çok düğümlü (Node A ↔ Node B doğrudan ve çift-CGNAT kör relay üzerinden) uçtan uca otomatik testler (`P2pTests.cs`) ve doğrulama
