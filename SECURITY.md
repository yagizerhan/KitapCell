# Güvenlik

## Açık bildirme

Bir güvenlik açığı bulduysan lütfen herkese açık hata kaydı açma. GitHub deposunda
**Security → Report a vulnerability** ile gizli bildirim gönder. Açığı, etkisini ve nasıl tekrarlanacağını yaz.
Bildirim birkaç gün içinde yanıtlanır; düzeltme yayınlanana kadar ayrıntılar paylaşılmaz.

## Desteklenen sürümler

Güvenlik düzeltmeleri en son sürüme yapılır. Güncellemek için yeni sürümü kurmak yeterlidir; veriler korunur ve
güncellemeden önce otomatik yedek alınır.

## Kurulumda dikkat edilecekler

- KitapCell varsayılan olarak sadece bu bilgisayardan (127.0.0.1) erişilir. "Ağda paylaş" yerel ağa açar;
  **internete açacaksan** önüne HTTPS veren bir ters vekil (Caddy, nginx, Traefik) koy ve `KitapCell__BehindProxy=true` ayarla.
- Varsayılan şifre yoktur; yönetici hesabı kurulumda oluşturulur. Üyelere verilen geçici şifreler ilk girişte değiştirilir.
- Misafir erişimi (giriş yapmadan katalog / okuma) Ayarlar'da kapalıdır; açarsan katalog herkese görünür.
- Yedek dosyaları (`backups/*.zip`) bütün üye bilgilerini içerir; güvenli bir yerde sakla.
- KOReader eşitlemesi hesap şifresini değil, ayrı bir eşitleme şifresini kullanır; istediğin an Kitaplığım'dan kapatabilirsin.

## Uygulanan korumalar

Oturum çerezi HttpOnly + SameSite=Lax, değiştiren isteklerde CSRF başlığı, CSP ve güvenlik başlıkları,
girişte hız sınırı, rol/şifre değişince oturumların düşmesi (güvenlik damgası), kapak indirmede SSRF koruması,
yüklenen dosyanın türünün içerikten anlaşılması, Zip Slip ve XML dış varlık koruması, dev görsel koruması,
CSV formül enjeksiyonu koruması, denetim günlüğü.
