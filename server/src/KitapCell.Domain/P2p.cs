namespace KitapCell.Domain;

/// <summary>
/// Ortak P2P kütüphanede bir davet kodunun verdiği yetkiler. Yönetici kodu üretirken seçer ve
/// alan özel anahtarıyla imzalar; sonradan değiştirilemez.
/// </summary>
[Flags]
public enum P2pPermissions
{
    None = 0,
    /// <summary>Kataloğu, kitap bilgilerini ve kapak özetlerini görme.</summary>
    ViewCatalog = 1 << 0,
    /// <summary>E-kitap dosyalarını eşlerden isteğe bağlı veya toplu indirebilme.</summary>
    DownloadFiles = 1 << 1,
    /// <summary>Kendi okuma durumu, puan ve yorumlarını ağda paylaşma (dosya paylaşmadan da).</summary>
    PostSocial = 1 << 2,
    /// <summary>Ağa kitap ekleme, güncelleme veya kaldırma.</summary>
    ManageBooks = 1 << 3,
    /// <summary>Yönetici: yeni davet kodu üretme, iptal etme, izin yönetimi.</summary>
    Admin = 1 << 4,

    Reader = ViewCatalog | DownloadFiles,
    SocialReader = ViewCatalog | DownloadFiles | PostSocial,
    SocialOnly = ViewCatalog | PostSocial,
    Contributor = ViewCatalog | DownloadFiles | PostSocial | ManageBooks,
    FullAdmin = ViewCatalog | DownloadFiles | PostSocial | ManageBooks | Admin,
}

/// <summary>
/// Kullanıcının taşınabilir kriptografik sosyal kimliği. Profil bilgisi kendi cihazında kalır;
/// katıldığı her ortak kütüphanede sanki hesabı varmış gibi otomatik senkronize edilir.
/// </summary>
public class UserP2pProfile
{
    public int UserId { get; set; }
    public User? User { get; set; }
    /// <summary>ECDSA P-256 açık anahtar (Base64url). Tüm ağlarda kullanıcıyı tekil tanımlar.</summary>
    public required string PublicKey { get; set; }
    /// <summary>Data Protection ile şifrelenmiş özel anahtar; cihazdan asla çıkmaz.</summary>
    public required string PrivateKeyProtected { get; set; }
    /// <summary>Okunabilir kısa kimlik parmak izi (örn. KC-7F3A-92B1).</summary>
    public required string Fingerprint { get; set; }
    public required string DisplayName { get; set; }
    public string? Bio { get; set; }
    /// <summary>Katıldığı ağlarda okuma/yorum/puan kayıtlarını (dosyasız) otomatik paylaşsın mı?</summary>
    public bool ShareSocialByDefault { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Merkezi sunucusuz, ortak anahtarlı P2P kütüphane ağı (topluluk, okul, arkadaş grubu).
/// </summary>
public class SharedSpace
{
    public int Id { get; set; }
    /// <summary>Alanı oluşturan yöneticinin ECDSA P-256 açık anahtarı (alanın kalıcı kimliği).</summary>
    public required string SpaceKey { get; set; }
    /// <summary>SpaceSecret'ın SHA-256 özeti; LAN keşfi ve yönlendirmede sırrı sızdırmadan kullanılır.</summary>
    public required string TopicHash { get; set; }
    /// <summary>32 baytlık alan sırrı (Data Protection ile şifreli).</summary>
    public required string SecretKeyProtected { get; set; }
    /// <summary>Yalnızca alanı oluşturan/yönetici düğümde bulunur; davet kodu imzalamak için.</summary>
    public string? AdminPrivateKeyProtected { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public P2pPermissions MyPermissions { get; set; }
    /// <summary>Yönetici imzalı yetki belgesi (eşlere gönderilerek yetki kanıtlanır).</summary>
    public required string MyGrantToken { get; set; }
    /// <summary>Açıkken ağdaki tüm e-kitap dosyaları otomatik indirilip çevrimdışı tutulur (seed).</summary>
    public bool KeepAllFilesOffline { get; set; }
    /// <summary>Açıkken ağdaki kitapların küçük kapak görselleri (320px) otomatik indirilir.</summary>
    public bool SyncCovers { get; set; } = true;
    /// <summary>CGNAT arkasındaki eşlerin buluşması için kör E2EE relay adresleri (JSON dizi).</summary>
    public string? RelayUrlsJson { get; set; }
    /// <summary>Kullanıcının kendi okuma/yorum/puan kayıtları bu ağla eşitlensin mi?</summary>
    public bool SyncMySocial { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSyncedAt { get; set; }

    public List<SpaceInvite> Invites { get; set; } = [];
    public List<SpacePeer> Peers { get; set; } = [];
    public List<SharedSpaceBook> Books { get; set; } = [];
    public List<SharedSpaceMember> Members { get; set; } = [];
    public List<SharedSpaceSocialEntry> SocialEntries { get; set; } = [];
}

/// <summary>Yöneticinin belirlediği izinlerle ürettiği taşınabilir davet kodu (KCP2P-1-…).</summary>
public class SpaceInvite
{
    public int Id { get; set; }
    public int SharedSpaceId { get; set; }
    public SharedSpace? SharedSpace { get; set; }
    public required string Label { get; set; }
    public P2pPermissions Permissions { get; set; }
    public required string Code { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>Aynı ortak kütüphanede bulunan diğer KitapCell düğümleri (LAN keşfi, davet veya PEX ile).</summary>
public class SpacePeer
{
    public int Id { get; set; }
    public int SharedSpaceId { get; set; }
    public SharedSpace? SharedSpace { get; set; }
    public required string NodeId { get; set; }
    public string? DisplayName { get; set; }
    public required string EndpointUrl { get; set; }
    public bool IsLan { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset? LastSyncAt { get; set; }
    public string? LastError { get; set; }
    public int KnownBookCount { get; set; }
}

/// <summary>
/// Ortak kütüphanedeki bir kitap meta verisi. Ağa girildiği an eşitlenir; e-kitap dosyası isteğe bağlı indirilir.
/// </summary>
public class SharedSpaceBook
{
    public int Id { get; set; }
    public int SharedSpaceId { get; set; }
    public SharedSpace? SharedSpace { get; set; }
    /// <summary>Eşler arasında kitabı tekil tanıyan sabit kimlik (GUID).</summary>
    public required string BookUid { get; set; }
    public required string Title { get; set; }
    public string? Subtitle { get; set; }
    public string Authors { get; set; } = "";
    public string? Isbn { get; set; }
    public string? Description { get; set; }
    public string? CategoryName { get; set; }
    public string? SeriesName { get; set; }
    public decimal? SeriesIndex { get; set; }
    public string Language { get; set; } = "tr";
    public int? PublishedYear { get; set; }

    public bool HasFile { get; set; }
    public string? FileSha256 { get; set; }
    public string? FileName { get; set; }
    public FileFormat? FileFormat { get; set; }
    public long? FileSizeBytes { get; set; }
    public string? CoverSha256 { get; set; }
    /// <summary>Kapak küçük resmi yerel önbellekte (covers/p2p/{sha256}.jpg) indirildiyse true.</summary>
    public bool HasLocalCover { get; set; }

    /// <summary>Yerel katalogla ilişkilendirilmiş eser kimliği (paylaşıldıysa veya indirildiyse).</summary>
    public int? LocalWorkId { get; set; }
    /// <summary>E-kitap dosyası yerel diskte mevcutsa ilgili DigitalFile kimliği; null ise henüz indirilmemiş.</summary>
    public int? LocalDigitalFileId { get; set; }

    public required string SourceNodeId { get; set; }
    public string? SourcePeerName { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }
}

/// <summary>Ortak kütüphanede görünen taşınabilir okur profili (kendi cihazından eşitlenir).</summary>
public class SharedSpaceMember
{
    public int Id { get; set; }
    public int SharedSpaceId { get; set; }
    public SharedSpace? SharedSpace { get; set; }
    public required string UserPublicKey { get; set; }
    public required string Fingerprint { get; set; }
    public required string DisplayName { get; set; }
    public string? Bio { get; set; }
    public P2pPermissions Permissions { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
}

/// <summary>
/// Kullanıcının ortak kütüphaneye yansıyan sosyal kitap ilişkisi (yalnızca kitap adı, okuma durumu,
/// puan ve yorum; kullanıcı hiçbir kitap dosyası paylaşmak zorunda değildir).
/// </summary>
public class SharedSpaceSocialEntry
{
    public int Id { get; set; }
    public int SharedSpaceId { get; set; }
    public SharedSpace? SharedSpace { get; set; }
    public required string EntryUid { get; set; }
    public required string UserPublicKey { get; set; }
    public required string UserDisplayName { get; set; }
    public required string BookTitle { get; set; }
    public string BookAuthors { get; set; } = "";
    public string? BookIsbn { get; set; }
    public string? SharedBookUid { get; set; }
    public ReadingStatus Status { get; set; }
    /// <summary>Yarım yıldız birimi (1–10); boşsa puanlanmamış.</summary>
    public int? Rating { get; set; }
    public string? Review { get; set; }
    public bool HasSpoilers { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    /// <summary>Kullanıcının kendi özel anahtarıyla attığı imza.</summary>
    public string? Signature { get; set; }
}
