# KitapCell Sıfır Maliyetli CGNAT Relay (Cloudflare Worker)

İki KitapCell kullanıcısı da farklı ev internetinde (**CGNAT** arkasında) ise ve hiç port açmadan yalnızca `KCP2P-1-…` davet kodunu paylaşarak bağlanmak istiyorsa, bu kör relay köprüsü kullanılabilir.

- **Sıfır maliyet:** Cloudflare Workers ücretsiz katmanında çalışır.
- **Sıfır veri / tam gizlilik:** Tüm katalog, kapak, sosyal yorum ve e-kitap parçaları `SpaceSecret` ile **AES-256-GCM** uçtan uca şifrelenir; relay sunucusu içeriği göremez ve diskte hiçbir şey tutmaz.
- **Alternatif:** Kendi erişilebilir KitapCell sunucunuz (Docker/VPS/okul bilgisayarı) varsa ayrıca Worker kurmanız gerekmez — her KitapCell sunucusu `/p2p/v1/relay/{topicHash}` uç noktasını yerleşik olarak sunar.

## 1 Dakikada Kurulum

```bash
cd tools/p2p-relay
npx wrangler deploy
```

Çıktıda verilen `https://kitapcell-p2p-relay.<hesabiniz>.workers.dev` adresini KitapCell → **Ortak Ağlar** → **Yeni ağ oluştur** (veya **Eşler → CGNAT Relay Tünelleri**) alanına yapıştırmanız yeterlidir. Bu adres davet kodunun içine otomatik gömülür; katılan kullanıcıların hiçbir ek ayar yapmasına gerek kalmaz.
