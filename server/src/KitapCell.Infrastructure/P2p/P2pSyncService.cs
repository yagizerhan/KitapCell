using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using KitapCell.Application.Catalog;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KitapCell.Infrastructure.P2p;

/// <summary>
/// P2P ortak kütüphanelerin çekirdek motoru: taşınabilir sosyal kimlik, izinli davet kodları,
/// eşler arası meta veri &amp; sosyal eşitleme, isteğe bağlı ve toplu e-kitap dosya aktarımı.
/// </summary>
public sealed class P2pSyncService
{
    public const string HttpClientName = "p2p";
    private const string ProtectorPurpose = "KitapCell.P2p.Secrets.v1";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly KitapCellDbContext _db;
    private readonly IDataProtector _protector;
    private readonly DataDirectory _dataDir;
    private readonly FileStore _fileStore;
    private readonly ICoverStore _coverStore;
    private readonly P2pRelayManager _relayManager;
    private readonly IHttpClientFactory _httpFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<P2pSyncService> _log;

    public P2pSyncService(
        KitapCellDbContext db,
        IDataProtectionProvider dp,
        DataDirectory dataDir,
        FileStore fileStore,
        ICoverStore coverStore,
        P2pRelayManager relayManager,
        IHttpClientFactory httpFactory,
        TimeProvider clock,
        ILogger<P2pSyncService> log)
    {
        _db = db;
        _protector = dp.CreateProtector(ProtectorPurpose);
        _dataDir = dataDir;
        _fileStore = fileStore;
        _coverStore = coverStore;
        _relayManager = relayManager;
        _httpFactory = httpFactory;
        _clock = clock;
        _log = log;
    }

    public string GetNodeId()
    {
        var path = Path.Combine(_dataDir.Keys, "p2p-node-id.txt");
        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path).Trim();
            if (!string.IsNullOrWhiteSpace(existing)) return existing;
        }
        var fresh = $"kc-node-{Guid.NewGuid():N}";
        Directory.CreateDirectory(_dataDir.Keys);
        File.WriteAllText(path, fresh);
        return fresh;
    }

    // ── Taşınabilir Sosyal Profil ────────────────────────────────────────────

    public async Task<UserP2pProfile> GetOrCreateProfileAsync(int userId, CancellationToken ct)
    {
        var existing = await _db.UserP2pProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (existing is not null) return existing;

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new KeyNotFoundException("Kullanıcı bulunamadı.");
        var kp = P2pCrypto.GenerateKeyPair();
        var profile = new UserP2pProfile
        {
            UserId = userId,
            PublicKey = kp.PublicKey,
            PrivateKeyProtected = _protector.Protect(kp.PrivateKey),
            Fingerprint = P2pCrypto.ComputeFingerprint(kp.PublicKey),
            DisplayName = user.DisplayName,
            Bio = null,
            ShareSocialByDefault = true,
            UpdatedAt = _clock.GetUtcNow()
        };
        _db.UserP2pProfiles.Add(profile);
        await _db.SaveChangesAsync(ct);
        return profile;
    }

    public async Task<P2pProfileDto> GetProfileDtoAsync(int userId, CancellationToken ct)
    {
        var p = await GetOrCreateProfileAsync(userId, ct);
        return new P2pProfileDto(p.PublicKey, p.Fingerprint, p.DisplayName, p.Bio, p.ShareSocialByDefault, GetNodeId());
    }

    public async Task<P2pProfileDto> UpdateProfileAsync(int userId, UpdateP2pProfileInput input, CancellationToken ct)
    {
        var name = input.DisplayName.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
            throw new ArgumentException("Görünen ad 1–120 karakter arasında olmalıdır.");

        var p = await GetOrCreateProfileAsync(userId, ct);
        p.DisplayName = name;
        p.Bio = string.IsNullOrWhiteSpace(input.Bio) ? null : input.Bio.Trim()[..Math.Min(input.Bio.Trim().Length, 500)];
        p.ShareSocialByDefault = input.ShareSocialByDefault;
        p.UpdatedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(ct);

        // Katılınan alanlardaki üye kaydını da anında güncelle.
        var members = await _db.SharedSpaceMembers.Where(m => m.UserPublicKey == p.PublicKey).ToListAsync(ct);
        foreach (var m in members)
        {
            m.DisplayName = p.DisplayName;
            m.Bio = p.Bio;
            m.LastSeenAt = p.UpdatedAt;
        }
        await _db.SaveChangesAsync(ct);

        return new P2pProfileDto(p.PublicKey, p.Fingerprint, p.DisplayName, p.Bio, p.ShareSocialByDefault, GetNodeId());
    }

    // ── Alan (Ortak Kütüphane) Yönetimi ──────────────────────────────────────

    public async Task<List<SharedSpaceSummaryDto>> ListSpacesAsync(CancellationToken ct)
    {
        var spaces = await _db.SharedSpaces
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        var ids = spaces.Select(s => s.Id).ToList();
        var bookCounts = await _db.SharedSpaceBooks
            .Where(b => ids.Contains(b.SharedSpaceId) && !b.IsDeleted)
            .GroupBy(b => b.SharedSpaceId)
            .Select(g => new { SpaceId = g.Key, Total = g.Count(), Downloaded = g.Count(b => b.LocalDigitalFileId != null) })
            .ToDictionaryAsync(x => x.SpaceId, ct);
        var memberCounts = await _db.SharedSpaceMembers
            .Where(m => ids.Contains(m.SharedSpaceId))
            .GroupBy(m => m.SharedSpaceId)
            .Select(g => new { SpaceId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SpaceId, x => x.Count, ct);
        var socialCounts = await _db.SharedSpaceSocialEntries
            .Where(e => ids.Contains(e.SharedSpaceId))
            .GroupBy(e => e.SharedSpaceId)
            .Select(g => new { SpaceId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SpaceId, x => x.Count, ct);
        var peerCounts = await _db.SpacePeers
            .Where(p => ids.Contains(p.SharedSpaceId))
            .GroupBy(p => p.SharedSpaceId)
            .Select(g => new { SpaceId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SpaceId, x => x.Count, ct);

        return spaces.Select(s =>
        {
            var bc = bookCounts.GetValueOrDefault(s.Id);
            return new SharedSpaceSummaryDto(
                s.Id, s.Name, s.Description, s.TopicHash, s.MyPermissions,
                s.MyPermissions.HasFlag(P2pPermissions.Admin) && s.AdminPrivateKeyProtected is not null,
                s.KeepAllFilesOffline, s.SyncMySocial, s.SyncCovers,
                bc?.Total ?? 0, bc?.Downloaded ?? 0,
                memberCounts.GetValueOrDefault(s.Id),
                socialCounts.GetValueOrDefault(s.Id),
                peerCounts.GetValueOrDefault(s.Id),
                P2pRelayManager.ParseRelayUrls(s.RelayUrlsJson).Count,
                s.CreatedAt, s.LastSyncedAt);
        }).ToList();
    }

    public async Task<SharedSpaceDetailDto?> GetSpaceDetailAsync(int spaceId, CancellationToken ct)
    {
        var s = await _db.SharedSpaces.AsNoTracking().FirstOrDefaultAsync(x => x.Id == spaceId && x.IsActive, ct);
        if (s is null) return null;

        var books = await _db.SharedSpaceBooks.AsNoTracking()
            .Where(b => b.SharedSpaceId == spaceId && !b.IsDeleted)
            .OrderByDescending(b => b.UpdatedAt)
            .Select(b => new SharedSpaceBookDto(
                b.Id, b.BookUid, b.Title, b.Subtitle, b.Authors, b.Isbn, b.Description,
                b.CategoryName, b.SeriesName, b.SeriesIndex, b.Language, b.PublishedYear,
                b.HasFile, b.FileSha256, b.FileName, b.FileFormat.HasValue ? b.FileFormat.Value.ToString().ToLowerInvariant() : null,
                b.FileSizeBytes, b.CoverSha256, b.HasLocalCover, b.LocalWorkId, b.LocalDigitalFileId, b.LocalDigitalFileId != null,
                b.SourcePeerName, b.UpdatedAt))
            .ToListAsync(ct);

        var members = await _db.SharedSpaceMembers.AsNoTracking()
            .Where(m => m.SharedSpaceId == spaceId)
            .OrderByDescending(m => m.LastSeenAt)
            .Select(m => new SharedSpaceMemberDto(m.Id, m.UserPublicKey, m.Fingerprint, m.DisplayName, m.Bio, m.Permissions, m.LastSeenAt))
            .ToListAsync(ct);

        var social = await _db.SharedSpaceSocialEntries.AsNoTracking()
            .Where(e => e.SharedSpaceId == spaceId)
            .OrderByDescending(e => e.UpdatedAt)
            .Select(e => new SharedSpaceSocialDto(
                e.Id, e.EntryUid, e.UserPublicKey, e.UserDisplayName, e.BookTitle, e.BookAuthors,
                e.BookIsbn, e.SharedBookUid, e.Status, e.Rating, e.Review, e.HasSpoilers, e.UpdatedAt))
            .ToListAsync(ct);

        var peers = await _db.SpacePeers.AsNoTracking()
            .Where(p => p.SharedSpaceId == spaceId)
            .OrderByDescending(p => p.LastSeenAt)
            .Select(p => new SpacePeerDto(p.Id, p.NodeId, p.DisplayName, p.EndpointUrl, p.IsLan, p.LastSeenAt, p.LastSyncAt, p.LastError, p.KnownBookCount))
            .ToListAsync(ct);

        var isAdmin = s.MyPermissions.HasFlag(P2pPermissions.Admin) && s.AdminPrivateKeyProtected is not null;
        var invites = isAdmin
            ? await _db.SpaceInvites.AsNoTracking()
                .Where(i => i.SharedSpaceId == spaceId && i.RevokedAt == null)
                .OrderByDescending(i => i.CreatedAt)
                .Select(i => new SpaceInviteDto(i.Id, i.Label, i.Permissions, i.Code, i.CreatedAt, i.ExpiresAt, i.RevokedAt))
                .ToListAsync(ct)
            : [];

        var relayUrls = P2pRelayManager.ParseRelayUrls(s.RelayUrlsJson);
        var connectedRelays = _relayManager.GetConnectedRelayCount(s.TopicHash);

        return new SharedSpaceDetailDto(
            s.Id, s.Name, s.Description, s.SpaceKey, s.TopicHash, s.MyPermissions, isAdmin,
            s.KeepAllFilesOffline, s.SyncMySocial, s.SyncCovers, relayUrls, connectedRelays, s.CreatedAt, s.LastSyncedAt,
            books, members, social, peers, invites);
    }

    public async Task<SharedSpaceSummaryDto> CreateSpaceAsync(int userId, CreateSpaceInput input, CancellationToken ct)
    {
        var name = input.Name.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 160)
            throw new ArgumentException("Kütüphane ağı adı 1–160 karakter arasında olmalıdır.");

        var now = _clock.GetUtcNow();
        var profile = await GetOrCreateProfileAsync(userId, ct);
        var spaceKp = P2pCrypto.GenerateKeyPair();
        var secret = P2pCrypto.GenerateSecret();
        var topicHash = P2pCrypto.ComputeTopicHash(secret);
        var adminGrant = P2pCrypto.CreateGrantToken(spaceKp.PublicKey, spaceKp.PrivateKey, P2pPermissions.FullAdmin, now, null);

        var space = new SharedSpace
        {
            SpaceKey = spaceKp.PublicKey,
            TopicHash = topicHash,
            SecretKeyProtected = _protector.Protect(secret),
            AdminPrivateKeyProtected = _protector.Protect(spaceKp.PrivateKey),
            Name = name,
            Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
            MyPermissions = P2pPermissions.FullAdmin,
            MyGrantToken = adminGrant,
            KeepAllFilesOffline = input.KeepAllFilesOffline,
            SyncCovers = input.SyncCovers,
            RelayUrlsJson = P2pRelayManager.SerializeRelayUrls(input.RelayUrls),
            SyncMySocial = input.SyncMySocial,
            IsActive = true,
            CreatedAt = now
        };
        _db.SharedSpaces.Add(space);
        await _db.SaveChangesAsync(ct);

        await UpsertMemberFromProfileAsync(space.Id, profile, space.MyPermissions, now, ct);
        if (space.SyncMySocial)
            await ExportLocalSocialAsync(space, userId, ct);

        var relays = P2pRelayManager.ParseRelayUrls(space.RelayUrlsJson);
        if (relays.Count > 0)
            await _relayManager.EnsureConnectedAsync(space.TopicHash, space.SpaceKey, secret, relays, ct);

        return (await ListSpacesAsync(ct)).First(x => x.Id == space.Id);
    }

    public async Task<SpaceInviteDto> CreateInviteAsync(
        int spaceId,
        int userId,
        CreateInviteInput input,
        IReadOnlyList<string> discoveredEndpoints,
        CancellationToken ct)
    {
        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.Id == spaceId && s.IsActive, ct)
            ?? throw new KeyNotFoundException("Ortak kütüphane bulunamadı.");
        if (!space.MyPermissions.HasFlag(P2pPermissions.Admin) || space.AdminPrivateKeyProtected is null)
            throw new UnauthorizedAccessException("Davet kodu üretmek için bu ağda yönetici yetkiniz olmalıdır.");

        var perms = P2pPermissions.None;
        if (input.ViewCatalog) perms |= P2pPermissions.ViewCatalog;
        if (input.DownloadFiles) perms |= P2pPermissions.DownloadFiles;
        if (input.PostSocial) perms |= P2pPermissions.PostSocial;
        if (input.ManageBooks) perms |= P2pPermissions.ManageBooks;
        if (input.Admin) perms |= P2pPermissions.Admin;
        if (perms == P2pPermissions.None) perms = P2pPermissions.ViewCatalog;

        var now = _clock.GetUtcNow();
        DateTimeOffset? expiresAt = input.ExpiresInDays is > 0 ? now.AddDays(Math.Min(input.ExpiresInDays.Value, 3650)) : null;

        var adminPriv = _protector.Unprotect(space.AdminPrivateKeyProtected);
        var secret = _protector.Unprotect(space.SecretKeyProtected);
        var grant = P2pCrypto.CreateGrantToken(space.SpaceKey, adminPriv, perms, now, expiresAt);

        var bootstrap = new List<string>();
        if (!string.IsNullOrWhiteSpace(input.PublicEndpointUrl))
        {
            var normalized = NormalizeEndpointUrl(input.PublicEndpointUrl);
            if (normalized is not null) bootstrap.Add(normalized);
        }
        foreach (var ep in discoveredEndpoints)
        {
            var normalized = NormalizeEndpointUrl(ep);
            if (normalized is not null && !bootstrap.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                bootstrap.Add(normalized);
        }

        var relays = P2pRelayManager.ParseRelayUrls(space.RelayUrlsJson);
        if (input.RelayUrls is { Length: > 0 })
        {
            foreach (var r in input.RelayUrls)
            {
                var t = r.Trim().TrimEnd('/');
                if (Uri.TryCreate(t, UriKind.Absolute, out _) && !relays.Contains(t, StringComparer.OrdinalIgnoreCase))
                    relays.Add(t);
            }
            space.RelayUrlsJson = P2pRelayManager.SerializeRelayUrls(relays);
        }
        if (relays.Count > 0)
            await _relayManager.EnsureConnectedAsync(space.TopicHash, space.SpaceKey, secret, relays, ct);

        var code = P2pCrypto.EncodeInvite(new P2pInvitePayload(
            1, space.SpaceKey, secret, space.Name, space.Description, grant, bootstrap.ToArray(),
            relays.Count > 0 ? relays.ToArray() : null));

        var invite = new SpaceInvite
        {
            SharedSpaceId = spaceId,
            Label = string.IsNullOrWhiteSpace(input.Label) ? "Davet Kodu" : input.Label.Trim()[..Math.Min(input.Label.Trim().Length, 160)],
            Permissions = perms,
            Code = code,
            CreatedByUserId = userId,
            CreatedAt = now,
            ExpiresAt = expiresAt
        };
        _db.SpaceInvites.Add(invite);
        await _db.SaveChangesAsync(ct);

        return new SpaceInviteDto(invite.Id, invite.Label, invite.Permissions, invite.Code, invite.CreatedAt, invite.ExpiresAt, invite.RevokedAt);
    }

    public async Task<SharedSpaceDetailDto> JoinSpaceAsync(int userId, JoinSpaceInput input, CancellationToken ct)
    {
        var now = _clock.GetUtcNow();
        var parsed = P2pCrypto.ParseAndVerifyInvite(input.InviteCode, now)
            ?? throw new ArgumentException("Geçersiz veya süresi dolmuş davet kodu. İmza doğrulanamadı.");

        var (invite, grant) = parsed;
        var topicHash = P2pCrypto.ComputeTopicHash(invite.SpaceSecret);
        var profile = await GetOrCreateProfileAsync(userId, ct);

        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.TopicHash == topicHash, ct);
        if (space is null)
        {
            space = new SharedSpace
            {
                SpaceKey = invite.SpaceKey,
                TopicHash = topicHash,
                SecretKeyProtected = _protector.Protect(invite.SpaceSecret),
                Name = string.IsNullOrWhiteSpace(invite.SpaceName) ? "Ortak Kütüphane" : invite.SpaceName.Trim(),
                Description = invite.Description,
                MyPermissions = grant.Permissions,
                MyGrantToken = invite.GrantToken,
                KeepAllFilesOffline = false,
                SyncCovers = input.DownloadCovers,
                RelayUrlsJson = P2pRelayManager.SerializeRelayUrls(invite.RelayUrls),
                SyncMySocial = profile.ShareSocialByDefault && grant.Permissions.HasFlag(P2pPermissions.PostSocial),
                IsActive = true,
                CreatedAt = now
            };
            _db.SharedSpaces.Add(space);
            await _db.SaveChangesAsync(ct);
        }
        else
        {
            space.IsActive = true;
            space.MyPermissions = grant.Permissions;
            space.MyGrantToken = invite.GrantToken;
            space.SyncCovers = input.DownloadCovers;
            var mergedRelays = P2pRelayManager.ParseRelayUrls(space.RelayUrlsJson)
                .Concat(invite.RelayUrls ?? [])
                .ToList();
            space.RelayUrlsJson = P2pRelayManager.SerializeRelayUrls(mergedRelays);
            if (!string.IsNullOrWhiteSpace(invite.SpaceName)) space.Name = invite.SpaceName.Trim();
            await _db.SaveChangesAsync(ct);
        }

        await UpsertMemberFromProfileAsync(space.Id, profile, space.MyPermissions, now, ct);

        // Davet içindeki veya elle girilen başlangıç eşlerini ekle.
        var endpoints = invite.BootstrapPeers.ToList();
        if (!string.IsNullOrWhiteSpace(input.PeerUrl)) endpoints.Insert(0, input.PeerUrl);
        foreach (var raw in endpoints)
        {
            var normalized = NormalizeEndpointUrl(raw);
            if (normalized is null) continue;
            await UpsertPeerAsync(space.Id, $"peer-{P2pCrypto.ComputeTopicHash(normalized)[..8]}", null, normalized, IsPrivateHost(normalized), now, ct);
        }

        if (space.SyncMySocial && space.MyPermissions.HasFlag(P2pPermissions.PostSocial))
            await ExportLocalSocialAsync(space, userId, ct);

        // Katılır katılmaz katalog ve sosyal verileri çek.
        await SyncSpaceAsync(space.Id, userId, ct);

        return (await GetSpaceDetailAsync(space.Id, ct))!;
    }

    public async Task UpdateSpaceAsync(int spaceId, UpdateSpaceInput input, CancellationToken ct)
    {
        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.Id == spaceId && s.IsActive, ct)
            ?? throw new KeyNotFoundException("Ortak kütüphane bulunamadı.");
        if (!string.IsNullOrWhiteSpace(input.Name)) space.Name = input.Name.Trim()[..Math.Min(input.Name.Trim().Length, 160)];
        if (input.Description is not null) space.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        if (input.KeepAllFilesOffline.HasValue) space.KeepAllFilesOffline = input.KeepAllFilesOffline.Value;
        if (input.SyncMySocial.HasValue) space.SyncMySocial = input.SyncMySocial.Value;
        if (input.SyncCovers.HasValue) space.SyncCovers = input.SyncCovers.Value;
        if (input.RelayUrls is not null)
        {
            space.RelayUrlsJson = P2pRelayManager.SerializeRelayUrls(input.RelayUrls);
            var relays = P2pRelayManager.ParseRelayUrls(space.RelayUrlsJson);
            if (relays.Count > 0)
                await _relayManager.EnsureConnectedAsync(space.TopicHash, space.SpaceKey, _protector.Unprotect(space.SecretKeyProtected), relays, ct);
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task DeleteSpaceAsync(int spaceId, CancellationToken ct)
    {
        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.Id == spaceId, ct)
            ?? throw new KeyNotFoundException("Ortak kütüphane bulunamadı.");
        _db.SharedSpaces.Remove(space);
        await _db.SaveChangesAsync(ct);
    }

    public async Task RevokeInviteAsync(int spaceId, int inviteId, CancellationToken ct)
    {
        var invite = await _db.SpaceInvites.FirstOrDefaultAsync(i => i.Id == inviteId && i.SharedSpaceId == spaceId, ct)
            ?? throw new KeyNotFoundException("Davet kodu bulunamadı.");
        invite.RevokedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(ct);
    }

    public async Task<SpacePeerDto> AddPeerAsync(int spaceId, AddPeerInput input, CancellationToken ct)
    {
        var exists = await _db.SharedSpaces.AnyAsync(s => s.Id == spaceId && s.IsActive, ct);
        if (!exists) throw new KeyNotFoundException("Ortak kütüphane bulunamadı.");

        var normalized = NormalizeEndpointUrl(input.EndpointUrl)
            ?? throw new ArgumentException("Geçerli bir http:// veya https:// eş adresi girin.");

        var peer = await UpsertPeerAsync(
            spaceId,
            $"peer-{P2pCrypto.ComputeTopicHash(normalized)[..8]}",
            string.IsNullOrWhiteSpace(input.DisplayName) ? null : input.DisplayName.Trim(),
            normalized,
            IsPrivateHost(normalized),
            _clock.GetUtcNow(),
            ct);
        return new SpacePeerDto(peer.Id, peer.NodeId, peer.DisplayName, peer.EndpointUrl, peer.IsLan, peer.LastSeenAt, peer.LastSyncAt, peer.LastError, peer.KnownBookCount);
    }

    // ── Kitap Paylaşma ve Taşınabilir Sosyal Dışa Aktarım ────────────────────

    public async Task<SharedSpaceBookDto> PublishLocalWorkAsync(int spaceId, int userId, PublishWorkInput input, CancellationToken ct)
    {
        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.Id == spaceId && s.IsActive, ct)
            ?? throw new KeyNotFoundException("Ortak kütüphane bulunamadı.");
        if (!space.MyPermissions.HasFlag(P2pPermissions.ManageBooks))
            throw new UnauthorizedAccessException("Bu ortak kütüphaneye kitap ekleme yetkiniz yok.");

        var work = await _db.Works
            .Include(w => w.Category)
            .Include(w => w.Series)
            .Include(w => w.Editions).ThenInclude(e => e.Files)
            .FirstOrDefaultAsync(w => w.Id == input.WorkId, ct)
            ?? throw new KeyNotFoundException("Yerel katalogda eser bulunamadı.");

        var edition = work.Editions.FirstOrDefault(e => e.Files.Count > 0) ?? work.Editions.FirstOrDefault();
        var file = input.IncludeFile ? edition?.Files.FirstOrDefault() : null;
        var profile = await GetOrCreateProfileAsync(userId, ct);
        var now = _clock.GetUtcNow();

        var existing = await _db.SharedSpaceBooks
            .FirstOrDefaultAsync(b => b.SharedSpaceId == spaceId && b.LocalWorkId == work.Id, ct);

        if (existing is null)
        {
            existing = new SharedSpaceBook
            {
                SharedSpaceId = spaceId,
                BookUid = Guid.NewGuid().ToString("N"),
                Title = work.Title,
                SourceNodeId = GetNodeId()
            };
            _db.SharedSpaceBooks.Add(existing);
        }

        string? coverSha = null;
        var hasLocalCover = false;
        var coverEdition = work.Editions.FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.CoverPath));
        if (coverEdition is not null)
        {
            var thumbPath = await _coverStore.ThumbnailAsync(coverEdition.Id, coverEdition.CoverPath, 320, ct);
            if (thumbPath is not null && File.Exists(thumbPath))
            {
                var bytes = await File.ReadAllBytesAsync(thumbPath, ct);
                coverSha = Convert.ToHexStringLower(SHA256.HashData(bytes));
                await SaveP2pCoverBytesAsync(coverSha, bytes, ct);
                hasLocalCover = true;
            }
        }

        existing.Title = work.Title;
        existing.Subtitle = work.Subtitle;
        existing.Authors = string.Join(", ", Work.SplitAuthors(work.AuthorNames));
        existing.Isbn = edition?.Isbn13 ?? edition?.Isbn10;
        existing.Description = work.Description;
        existing.CategoryName = work.Category?.Name;
        existing.SeriesName = work.Series?.Name;
        existing.SeriesIndex = work.SeriesIndex;
        existing.Language = work.Language;
        existing.PublishedYear = edition?.PublishedYear ?? work.FirstPublishedYear;
        existing.HasFile = file is not null;
        existing.FileSha256 = file?.Sha256;
        existing.FileName = file is not null ? $"{work.Title}{FileFormats.Extension(file.Format)}" : null;
        existing.FileFormat = file?.Format;
        existing.FileSizeBytes = file?.SizeBytes;
        existing.CoverSha256 = coverSha;
        existing.HasLocalCover = hasLocalCover;
        existing.LocalWorkId = work.Id;
        existing.LocalDigitalFileId = file?.Id;
        existing.SourceNodeId = GetNodeId();
        existing.SourcePeerName = profile.DisplayName;
        existing.UpdatedAt = now;
        existing.IsDeleted = false;

        await _db.SaveChangesAsync(ct);

        return new SharedSpaceBookDto(
            existing.Id, existing.BookUid, existing.Title, existing.Subtitle, existing.Authors, existing.Isbn,
            existing.Description, existing.CategoryName, existing.SeriesName, existing.SeriesIndex, existing.Language,
            existing.PublishedYear, existing.HasFile, existing.FileSha256, existing.FileName,
            existing.FileFormat?.ToString().ToLowerInvariant(), existing.FileSizeBytes,
            existing.CoverSha256, existing.HasLocalCover,
            existing.LocalWorkId, existing.LocalDigitalFileId, existing.LocalDigitalFileId != null,
            existing.SourcePeerName, existing.UpdatedAt);
    }

    /// <summary>
    /// Kullanıcının gizli olmayan yerel okuma kayıtlarını (kitap adı, yazar, okuma durumu, puan, yorum)
    /// dosya paylaşma zorunluluğu olmadan imzalayarak ortak kütüphaneye aktarır.
    /// </summary>
    public async Task ExportLocalSocialAsync(SharedSpace space, int userId, CancellationToken ct)
    {
        if (!space.SyncMySocial || !space.MyPermissions.HasFlag(P2pPermissions.PostSocial))
            return;

        var profile = await GetOrCreateProfileAsync(userId, ct);
        var privKey = _protector.Unprotect(profile.PrivateKeyProtected);
        var now = _clock.GetUtcNow();

        await UpsertMemberFromProfileAsync(space.Id, profile, space.MyPermissions, now, ct);

        var localBooks = await _db.UserBooks.AsNoTracking()
            .Include(ub => ub.Work!).ThenInclude(w => w.Editions)
            .Where(ub => ub.UserId == userId && !ub.IsPrivate)
            .ToListAsync(ct);

        var spaceBooksByLocalWork = await _db.SharedSpaceBooks.AsNoTracking()
            .Where(b => b.SharedSpaceId == space.Id && b.LocalWorkId != null && !b.IsDeleted)
            .ToDictionaryAsync(b => b.LocalWorkId!.Value, b => b.BookUid, ct);

        foreach (var ub in localBooks)
        {
            if (ub.Work is null) continue;
            var authors = string.Join(", ", Work.SplitAuthors(ub.Work.AuthorNames));
            var isbn = ub.Work.Editions.Select(e => e.Isbn13 ?? e.Isbn10).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            var entryUid = $"{profile.Fingerprint}:{ub.WorkId}";
            var updatedMs = ub.UpdatedAt.ToUnixTimeMilliseconds();
            var canonical = P2pCrypto.SocialEntryCanonical(
                entryUid, profile.PublicKey, ub.Work.Title, authors, isbn,
                ub.Status, ub.Rating, ub.Review, ub.HasSpoilers, updatedMs);
            var sig = P2pCrypto.Sign(privKey, canonical);

            var existing = await _db.SharedSpaceSocialEntries
                .FirstOrDefaultAsync(e => e.SharedSpaceId == space.Id && e.EntryUid == entryUid, ct);
            if (existing is null)
            {
                existing = new SharedSpaceSocialEntry
                {
                    SharedSpaceId = space.Id,
                    EntryUid = entryUid,
                    UserPublicKey = profile.PublicKey,
                    UserDisplayName = profile.DisplayName,
                    BookTitle = ub.Work.Title
                };
                _db.SharedSpaceSocialEntries.Add(existing);
            }

            existing.UserDisplayName = profile.DisplayName;
            existing.BookTitle = ub.Work.Title;
            existing.BookAuthors = authors;
            existing.BookIsbn = isbn;
            existing.SharedBookUid = spaceBooksByLocalWork.GetValueOrDefault(ub.WorkId);
            existing.Status = ub.Status;
            existing.Rating = ub.Rating;
            existing.Review = ub.Review;
            existing.HasSpoilers = ub.HasSpoilers;
            existing.UpdatedAt = ub.UpdatedAt;
            existing.Signature = sig;
        }

        await _db.SaveChangesAsync(ct);
    }

    // ── Eşler Arası Protokol (Gelen ve Giden Senkronizasyon) ─────────────────

    public async Task<(SharedSpace Space, P2pGrantPayload Grant)?> AuthenticatePeerRequestAsync(
        string topicHash,
        string method,
        string path,
        string? timestampHeader,
        string? grantHeader,
        string? authHeader,
        CancellationToken ct)
    {
        if (!long.TryParse(timestampHeader, out var ts) || string.IsNullOrWhiteSpace(grantHeader) || string.IsNullOrWhiteSpace(authHeader))
            return null;

        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.TopicHash == topicHash && s.IsActive, ct);
        if (space is null) return null;

        var secret = _protector.Unprotect(space.SecretKeyProtected);
        var now = _clock.GetUtcNow();
        if (!P2pCrypto.VerifyRequestHmac(secret, method, path, ts, grantHeader, authHeader, now))
            return null;

        var grant = P2pCrypto.VerifyGrantToken(grantHeader, space.SpaceKey, now);
        if (grant is null) return null;

        return (space, grant);
    }

    public async Task<P2pSyncResponse> HandleIncomingSyncAsync(
        SharedSpace space,
        P2pGrantPayload peerGrant,
        P2pSyncRequest req,
        CancellationToken ct)
    {
        var now = _clock.GetUtcNow();

        // Gönderen eşi kaydet (varsa).
        if (!string.IsNullOrWhiteSpace(req.SenderEndpointUrl))
        {
            var ep = NormalizeEndpointUrl(req.SenderEndpointUrl);
            if (ep is not null && !string.Equals(req.SenderNodeId, GetNodeId(), StringComparison.Ordinal))
                await UpsertPeerAsync(space.Id, req.SenderNodeId, req.SenderDisplayName, ep, IsPrivateHost(ep), now, ct);
        }

        await ApplyDeltaAsync(space, peerGrant.Permissions, req.Books, req.Members, req.SocialEntries, req.Peers, now, ct);
        space.LastSyncedAt = now;
        await _db.SaveChangesAsync(ct);

        return await BuildSyncResponseAsync(space, ct);
    }

    public async Task<SyncSummaryDto> SyncSpaceAsync(int spaceId, int? actorUserId, CancellationToken ct)
    {
        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.Id == spaceId && s.IsActive, ct)
            ?? throw new KeyNotFoundException("Ortak kütüphane bulunamadı.");

        if (actorUserId.HasValue && space.SyncMySocial && space.MyPermissions.HasFlag(P2pPermissions.PostSocial))
            await ExportLocalSocialAsync(space, actorUserId.Value, ct);
        else if (space.SyncMySocial && space.MyPermissions.HasFlag(P2pPermissions.PostSocial))
        {
            var firstProfile = await _db.UserP2pProfiles.AsNoTracking().FirstOrDefaultAsync(ct);
            if (firstProfile is not null)
                await ExportLocalSocialAsync(space, firstProfile.UserId, ct);
        }

        var peers = await _db.SpacePeers.Where(p => p.SharedSpaceId == spaceId).ToListAsync(ct);
        var secret = _protector.Unprotect(space.SecretKeyProtected);
        var myNodeId = GetNodeId();
        var myName = (await _db.UserP2pProfiles.AsNoTracking().FirstOrDefaultAsync(ct))?.DisplayName ?? space.Name;
        var reqPayload = await BuildSyncRequestAsync(space, myNodeId, myName, ct);
        var path = $"/p2p/v1/spaces/{space.TopicHash}/sync";
        var client = _httpFactory.CreateClient(HttpClientName);

        var contacted = 0;
        var succeeded = 0;
        string? lastError = null;

        foreach (var peer in peers)
        {
            contacted++;
            var now = _clock.GetUtcNow();
            try
            {
                var ts = now.ToUnixTimeSeconds();
                var hmac = P2pCrypto.ComputeRequestHmac(secret, "POST", path, ts, space.MyGrantToken);
                using var httpReq = new HttpRequestMessage(HttpMethod.Post, $"{peer.EndpointUrl.TrimEnd('/')}{path}")
                {
                    Content = JsonContent.Create(reqPayload, options: Json)
                };
                httpReq.Headers.Add("X-KC-Timestamp", ts.ToString());
                httpReq.Headers.Add("X-KC-Grant", space.MyGrantToken);
                httpReq.Headers.Add("X-KC-Auth", hmac);

                using var res = await client.SendAsync(httpReq, ct);
                if (!res.IsSuccessStatusCode)
                {
                    peer.LastError = $"HTTP {(int)res.StatusCode}";
                    lastError = peer.LastError;
                    continue;
                }

                var syncRes = await res.Content.ReadFromJsonAsync<P2pSyncResponse>(Json, ct);
                if (syncRes is null) continue;

                // Karşı eşten gelen kitap ve sosyal verileri uygula (kendi alanımızdaki yetki zaten doğrulandı).
                await ApplyDeltaAsync(
                    space,
                    P2pPermissions.FullAdmin,
                    syncRes.Books,
                    syncRes.Members,
                    syncRes.SocialEntries,
                    syncRes.Peers,
                    now,
                    ct);

                peer.NodeId = string.IsNullOrWhiteSpace(syncRes.NodeId) ? peer.NodeId : syncRes.NodeId;
                peer.LastSeenAt = now;
                peer.LastSyncAt = now;
                peer.LastError = null;
                peer.KnownBookCount = syncRes.Books.Count(b => !b.IsDeleted);
                space.LastSyncedAt = now;
                succeeded++;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                peer.LastError = ex.Message.Length > 200 ? ex.Message[..200] : ex.Message;
                lastError = peer.LastError;
                _log.LogDebug(ex, "P2P eşitleme başarısız: {Peer}", peer.EndpointUrl);
            }
        }

        await _db.SaveChangesAsync(ct);

        // CGNAT arkasındaki eşler için kör E2EE WebSocket relay üzerinden de eşitle.
        var relayUrls = P2pRelayManager.ParseRelayUrls(space.RelayUrlsJson);
        if (relayUrls.Count > 0)
        {
            await _relayManager.EnsureConnectedAsync(space.TopicHash, space.SpaceKey, secret, relayUrls, ct);
            if (_relayManager.GetConnectedRelayCount(space.TopicHash) > 0)
            {
                contacted++;
                var rpcRes = await _relayManager.SendRpcAsync(
                    space.TopicHash,
                    secret,
                    new RelayRpcRequest("sync", space.MyGrantToken, Sync: reqPayload),
                    TimeSpan.FromSeconds(8),
                    ct);
                if (rpcRes is { StatusCode: 200, Sync: not null })
                {
                    var now = _clock.GetUtcNow();
                    await ApplyDeltaAsync(
                        space,
                        P2pPermissions.FullAdmin,
                        rpcRes.Sync.Books,
                        rpcRes.Sync.Members,
                        rpcRes.Sync.SocialEntries,
                        rpcRes.Sync.Peers,
                        now,
                        ct);
                    space.LastSyncedAt = now;
                    succeeded++;
                    await _db.SaveChangesAsync(ct);
                }
            }
        }

        // Kullanıcı kapak küçük resimlerini istedi ise eksikleri eşlerden / relay üzerinden çek.
        if (space.SyncCovers)
            await SyncMissingCoversAsync(space, secret, ct);

        var booksTotal = await _db.SharedSpaceBooks.CountAsync(b => b.SharedSpaceId == spaceId && !b.IsDeleted, ct);
        var socialTotal = await _db.SharedSpaceSocialEntries.CountAsync(e => e.SharedSpaceId == spaceId, ct);
        return new SyncSummaryDto(contacted, succeeded, booksTotal, socialTotal, lastError);
    }

    // ── Kapak Küçük Resimleri (İsteğe Bağlı) ─────────────────────────────────

    private string P2pCoverPath(string sha256) =>
        Path.Combine(_dataDir.Covers, "p2p", $"{sha256.Trim().ToLowerInvariant()}.jpg");

    private async Task SaveP2pCoverBytesAsync(string sha256, byte[] bytes, CancellationToken ct)
    {
        var path = P2pCoverPath(sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
            await File.WriteAllBytesAsync(path, bytes, ct);
    }

    public async Task<string?> ResolveSharedCoverPathAsync(int spaceId, string sha256, CancellationToken ct)
    {
        var normalized = sha256.Trim().ToLowerInvariant();
        if (normalized.Length != 64 || !normalized.All(c => char.IsAsciiHexDigitLower(c)))
            return null;
        var exists = await _db.SharedSpaceBooks.AsNoTracking()
            .AnyAsync(b => b.SharedSpaceId == spaceId && !b.IsDeleted && b.CoverSha256 == normalized, ct);
        if (!exists) return null;
        var path = P2pCoverPath(normalized);
        return File.Exists(path) ? path : null;
    }

    public async Task<int> SyncMissingCoversAsync(SharedSpace space, string secret, CancellationToken ct)
    {
        var missing = await _db.SharedSpaceBooks
            .Where(b => b.SharedSpaceId == space.Id && !b.IsDeleted && b.CoverSha256 != null && !b.HasLocalCover)
            .ToListAsync(ct);
        if (missing.Count == 0) return 0;

        var peers = await _db.SpacePeers.AsNoTracking()
            .Where(p => p.SharedSpaceId == space.Id)
            .OrderByDescending(p => p.LastSyncAt ?? p.LastSeenAt)
            .ToListAsync(ct);
        var client = _httpFactory.CreateClient(HttpClientName);
        var downloaded = 0;

        foreach (var book in missing)
        {
            var sha = book.CoverSha256!.Trim().ToLowerInvariant();
            if (File.Exists(P2pCoverPath(sha)))
            {
                book.HasLocalCover = true;
                continue;
            }

            byte[]? bytes = null;
            var path = $"/p2p/v1/spaces/{space.TopicHash}/covers/{sha}";
            foreach (var peer in peers)
            {
                try
                {
                    var ts = _clock.GetUtcNow().ToUnixTimeSeconds();
                    var hmac = P2pCrypto.ComputeRequestHmac(secret, "GET", path, ts, space.MyGrantToken);
                    using var req = new HttpRequestMessage(HttpMethod.Get, $"{peer.EndpointUrl.TrimEnd('/')}{path}");
                    req.Headers.Add("X-KC-Timestamp", ts.ToString());
                    req.Headers.Add("X-KC-Grant", space.MyGrantToken);
                    req.Headers.Add("X-KC-Auth", hmac);

                    using var res = await client.SendAsync(req, ct);
                    if (!res.IsSuccessStatusCode) continue;
                    var candidate = await res.Content.ReadAsByteArrayAsync(ct);
                    if (candidate.Length is > 0 and <= 512 * 1024
                        && string.Equals(Convert.ToHexStringLower(SHA256.HashData(candidate)), sha, StringComparison.Ordinal))
                    {
                        bytes = candidate;
                        break;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            }

            // Doğrudan eşten alınamadıysa CGNAT relay tünelinden iste.
            if (bytes is null && _relayManager.GetConnectedRelayCount(space.TopicHash) > 0)
            {
                var rpcRes = await _relayManager.SendRpcAsync(
                    space.TopicHash,
                    secret,
                    new RelayRpcRequest("cover", space.MyGrantToken, Sha256: sha),
                    TimeSpan.FromSeconds(8),
                    ct);
                if (rpcRes is { StatusCode: 200, BinaryBase64: not null })
                {
                    try
                    {
                        var candidate = Convert.FromBase64String(rpcRes.BinaryBase64);
                        if (candidate.Length is > 0 and <= 512 * 1024
                            && string.Equals(Convert.ToHexStringLower(SHA256.HashData(candidate)), sha, StringComparison.Ordinal))
                            bytes = candidate;
                    }
                    catch (FormatException) { }
                }
            }

            if (bytes is not null)
            {
                await SaveP2pCoverBytesAsync(sha, bytes, ct);
                book.HasLocalCover = true;
                downloaded++;
            }
        }

        await _db.SaveChangesAsync(ct);
        return downloaded;
    }

    // ── İsteğe Bağlı & Toplu E-Kitap Dosya İndirme ───────────────────────────

    public async Task<string?> ResolveSharedBlobPathAsync(int spaceId, string sha256, CancellationToken ct)
    {
        var normalizedSha = sha256.Trim().ToLowerInvariant();
        var book = await _db.SharedSpaceBooks.AsNoTracking()
            .FirstOrDefaultAsync(b => b.SharedSpaceId == spaceId && !b.IsDeleted && b.HasFile && b.FileSha256 == normalizedSha, ct);
        if (book is null) return null;

        var df = book.LocalDigitalFileId.HasValue
            ? await _db.DigitalFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == book.LocalDigitalFileId.Value, ct)
            : await _db.DigitalFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Sha256 == normalizedSha, ct);
        if (df is null) return null;

        return _fileStore.Resolve(df.RelativePath);
    }

    public async Task<DownloadFileResultDto> DownloadBookFileAsync(int spaceId, int bookId, CancellationToken ct)
    {
        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.Id == spaceId && s.IsActive, ct)
            ?? throw new KeyNotFoundException("Ortak kütüphane bulunamadı.");
        if (!space.MyPermissions.HasFlag(P2pPermissions.DownloadFiles))
            throw new UnauthorizedAccessException("Bu ağda e-kitap dosyası indirme yetkiniz yok.");

        var book = await _db.SharedSpaceBooks.FirstOrDefaultAsync(b => b.Id == bookId && b.SharedSpaceId == spaceId && !b.IsDeleted, ct)
            ?? throw new KeyNotFoundException("Paylaşılan kitap bulunamadı.");
        if (!book.HasFile || string.IsNullOrWhiteSpace(book.FileSha256))
            throw new InvalidOperationException("Bu kitap kaydı yalnızca meta veri içeriyor; paylaşılabilir dosyası yok.");

        // Zaten yerel diskte aynı SHA-256 varsa yeniden indirmeden bağla.
        var existingFile = await _db.DigitalFiles.Include(f => f.Edition)
            .FirstOrDefaultAsync(f => f.Sha256 == book.FileSha256, ct);
        if (existingFile is not null && _fileStore.Resolve(existingFile.RelativePath) is not null)
        {
            book.LocalDigitalFileId = existingFile.Id;
            book.LocalWorkId ??= existingFile.Edition?.WorkId;
            await _db.SaveChangesAsync(ct);
            return new DownloadFileResultDto(book.Id, existingFile.Edition!.WorkId, existingFile.Id,
                book.FileName ?? $"{book.Title}{FileFormats.Extension(existingFile.Format)}", existingFile.SizeBytes);
        }

        var peers = await _db.SpacePeers.AsNoTracking()
            .Where(p => p.SharedSpaceId == spaceId)
            .OrderByDescending(p => p.LastSyncAt ?? p.LastSeenAt)
            .ToListAsync(ct);

        var secret = _protector.Unprotect(space.SecretKeyProtected);
        var path = $"/p2p/v1/spaces/{space.TopicHash}/blobs/{book.FileSha256}";
        var client = _httpFactory.CreateClient(HttpClientName);

        StoredFile? stored = null;
        string? lastErr = null;
        foreach (var peer in peers)
        {
            try
            {
                var ts = _clock.GetUtcNow().ToUnixTimeSeconds();
                var hmac = P2pCrypto.ComputeRequestHmac(secret, "GET", path, ts, space.MyGrantToken);
                using var req = new HttpRequestMessage(HttpMethod.Get, $"{peer.EndpointUrl.TrimEnd('/')}{path}");
                req.Headers.Add("X-KC-Timestamp", ts.ToString());
                req.Headers.Add("X-KC-Grant", space.MyGrantToken);
                req.Headers.Add("X-KC-Auth", hmac);

                using var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                if (!res.IsSuccessStatusCode)
                {
                    lastErr = $"HTTP {(int)res.StatusCode}";
                    continue;
                }

                await using var stream = await res.Content.ReadAsStreamAsync(ct);
                var candidate = await _fileStore.SaveAsync(stream, ct);
                if (!string.Equals(candidate.Sha256, book.FileSha256, StringComparison.OrdinalIgnoreCase))
                {
                    _fileStore.DeleteIfExists(candidate.RelativePath);
                    lastErr = "Dosya bütünlüğü (SHA-256) eşleşmedi.";
                    continue;
                }
                stored = candidate;
                break;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException)
            {
                lastErr = ex.Message;
            }
        }

        // Doğrudan eşten indirilemediyse CGNAT E2EE WebSocket relay üzerinden parçalı (chunked) indir.
        if (stored is null)
        {
            var relayUrls = P2pRelayManager.ParseRelayUrls(space.RelayUrlsJson);
            if (relayUrls.Count > 0)
                await _relayManager.EnsureConnectedAsync(space.TopicHash, space.SpaceKey, secret, relayUrls, ct);

            if (_relayManager.GetConnectedRelayCount(space.TopicHash) > 0)
            {
                using var ms = new MemoryStream();
                var ok = true;
                var totalChunks = 1;
                for (var idx = 0; idx < totalChunks; idx++)
                {
                    var rpc = await _relayManager.SendRpcAsync(
                        space.TopicHash,
                        secret,
                        new RelayRpcRequest("blob", space.MyGrantToken, Sha256: book.FileSha256, ChunkIndex: idx),
                        TimeSpan.FromSeconds(15),
                        ct);
                    if (rpc is null || rpc.StatusCode != 200 || rpc.BinaryBase64 is null)
                    {
                        lastErr = rpc?.Error ?? $"Relay HTTP {rpc?.StatusCode ?? 504}";
                        ok = false;
                        break;
                    }
                    totalChunks = Math.Max(1, rpc.TotalChunks);
                    var chunk = Convert.FromBase64String(rpc.BinaryBase64);
                    ms.Write(chunk, 0, chunk.Length);
                }

                if (ok && ms.Length > 0)
                {
                    ms.Position = 0;
                    var candidate = await _fileStore.SaveAsync(ms, ct);
                    if (string.Equals(candidate.Sha256, book.FileSha256, StringComparison.OrdinalIgnoreCase))
                        stored = candidate;
                    else
                    {
                        _fileStore.DeleteIfExists(candidate.RelativePath);
                        lastErr = "Relay üzerinden gelen dosyanın SHA-256 bütünlüğü eşleşmedi.";
                    }
                }
            }
        }

        if (stored is null)
            throw new InvalidOperationException($"Dosya şu an çevrimiçi hiçbir eşten indirilemedi ({lastErr ?? "eş bulunamadı"}).");

        // Yerel katalogda Work + Edition + DigitalFile oluştur ki yerleşik okuyucuda açılsın.
        var now = _clock.GetUtcNow();
        var cat = await _db.Categories.OrderBy(c => c.SortOrder).FirstAsync(ct);
        var work = new Work
        {
            Title = book.Title,
            Subtitle = book.Subtitle,
            CategoryId = cat.Id,
            Description = book.Description,
            Language = string.IsNullOrWhiteSpace(book.Language) ? "tr" : book.Language,
            FirstPublishedYear = book.PublishedYear,
            AuthorNames = string.Join('\n', book.Authors.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
            SearchText = TextFold.Fold($"{book.Title} {book.Authors} {book.SeriesName}"),
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.Works.Add(work);
        await _db.SaveChangesAsync(ct);

        var edition = new Edition
        {
            WorkId = work.Id,
            Isbn13 = !string.IsNullOrWhiteSpace(book.Isbn) && !await _db.Editions.AnyAsync(e => e.Isbn13 == book.Isbn, ct) ? book.Isbn : null,
            PublishedYear = book.PublishedYear,
            MetadataSource = MetadataSource.Manual
        };
        _db.Editions.Add(edition);
        await _db.SaveChangesAsync(ct);

        var fullPath = _fileStore.Resolve(stored.RelativePath)!;
        var df = new DigitalFile
        {
            EditionId = edition.Id,
            Format = stored.Format,
            RelativePath = stored.RelativePath,
            SizeBytes = stored.SizeBytes,
            Sha256 = stored.Sha256,
            PartialMd5 = FileStore.PartialMd5(fullPath),
            AddedAt = now
        };
        _db.DigitalFiles.Add(df);
        await _db.SaveChangesAsync(ct);

        book.LocalWorkId = work.Id;
        book.LocalDigitalFileId = df.Id;
        await _db.SaveChangesAsync(ct);

        return new DownloadFileResultDto(book.Id, work.Id, df.Id,
            book.FileName ?? $"{book.Title}{FileFormats.Extension(df.Format)}", df.SizeBytes);
    }

    public async Task<DownloadAllResultDto> DownloadAllFilesAsync(int spaceId, CancellationToken ct)
    {
        var books = await _db.SharedSpaceBooks.AsNoTracking()
            .Where(b => b.SharedSpaceId == spaceId && !b.IsDeleted && b.HasFile && b.FileSha256 != null)
            .Select(b => new { b.Id, b.LocalDigitalFileId })
            .ToListAsync(ct);

        int downloaded = 0, already = 0, failed = 0;
        foreach (var b in books)
        {
            if (b.LocalDigitalFileId.HasValue)
            {
                already++;
                continue;
            }
            try
            {
                await DownloadBookFileAsync(spaceId, b.Id, ct);
                downloaded++;
            }
            catch (Exception ex)
            {
                _log.LogDebug(ex, "Toplu indirmede kitap atlandı: {BookId}", b.Id);
                failed++;
            }
        }
        return new DownloadAllResultDto(downloaded, already, failed);
    }

    public async Task RegisterDiscoveredLanPeerAsync(string topicHash, string remoteNodeId, string endpointUrl, CancellationToken ct)
    {
        if (string.Equals(remoteNodeId, GetNodeId(), StringComparison.Ordinal)) return;
        var space = await _db.SharedSpaces.FirstOrDefaultAsync(s => s.TopicHash == topicHash && s.IsActive, ct);
        if (space is null) return;
        var normalized = NormalizeEndpointUrl(endpointUrl);
        if (normalized is null) return;

        var existing = await _db.SpacePeers.FirstOrDefaultAsync(p => p.SharedSpaceId == space.Id && p.EndpointUrl == normalized, ct);
        var isNew = existing is null;
        await UpsertPeerAsync(space.Id, remoteNodeId, "Yerel Ağ Eşi", normalized, isLan: true, _clock.GetUtcNow(), ct);
        if (isNew)
            await SyncSpaceAsync(space.Id, null, ct);
    }

    // ── Yardımcılar ──────────────────────────────────────────────────────────

    private async Task UpsertMemberFromProfileAsync(int spaceId, UserP2pProfile profile, P2pPermissions perms, DateTimeOffset now, CancellationToken ct)
    {
        var m = await _db.SharedSpaceMembers.FirstOrDefaultAsync(x => x.SharedSpaceId == spaceId && x.UserPublicKey == profile.PublicKey, ct);
        if (m is null)
        {
            _db.SharedSpaceMembers.Add(new SharedSpaceMember
            {
                SharedSpaceId = spaceId,
                UserPublicKey = profile.PublicKey,
                Fingerprint = profile.Fingerprint,
                DisplayName = profile.DisplayName,
                Bio = profile.Bio,
                Permissions = perms,
                LastSeenAt = now
            });
        }
        else
        {
            m.DisplayName = profile.DisplayName;
            m.Bio = profile.Bio;
            m.Permissions = perms;
            m.LastSeenAt = now;
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task<SpacePeer> UpsertPeerAsync(
        int spaceId, string nodeId, string? displayName, string endpointUrl, bool isLan, DateTimeOffset now, CancellationToken ct)
    {
        var peer = await _db.SpacePeers.FirstOrDefaultAsync(p => p.SharedSpaceId == spaceId && p.EndpointUrl == endpointUrl, ct);
        if (peer is null)
        {
            peer = new SpacePeer
            {
                SharedSpaceId = spaceId,
                NodeId = nodeId,
                DisplayName = displayName,
                EndpointUrl = endpointUrl,
                IsLan = isLan,
                LastSeenAt = now
            };
            _db.SpacePeers.Add(peer);
        }
        else
        {
            peer.NodeId = nodeId;
            if (!string.IsNullOrWhiteSpace(displayName)) peer.DisplayName = displayName;
            peer.IsLan = isLan;
            peer.LastSeenAt = now;
        }
        await _db.SaveChangesAsync(ct);
        return peer;
    }

    private async Task ApplyDeltaAsync(
        SharedSpace space,
        P2pPermissions allowedSenderPermissions,
        List<P2pBookWire> books,
        List<P2pMemberWire> members,
        List<P2pSocialEntryWire> socialEntries,
        List<P2pPeerHintWire> peers,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var myNodeId = GetNodeId();

        if (allowedSenderPermissions.HasFlag(P2pPermissions.ManageBooks))
        {
            foreach (var b in books)
            {
                var incomingUpdated = DateTimeOffset.FromUnixTimeMilliseconds(b.UpdatedAtUnixMs);
                var existing = await _db.SharedSpaceBooks
                    .FirstOrDefaultAsync(x => x.SharedSpaceId == space.Id && x.BookUid == b.BookUid, ct);
                if (existing is not null && existing.UpdatedAt >= incomingUpdated)
                    continue;

                if (existing is null)
                {
                    existing = new SharedSpaceBook
                    {
                        SharedSpaceId = space.Id,
                        BookUid = b.BookUid,
                        Title = b.Title,
                        SourceNodeId = b.SourceNodeId
                    };
                    _db.SharedSpaceBooks.Add(existing);
                }

                existing.Title = b.Title;
                existing.Subtitle = b.Subtitle;
                existing.Authors = b.Authors;
                existing.Isbn = b.Isbn;
                existing.Description = b.Description;
                existing.CategoryName = b.CategoryName;
                existing.SeriesName = b.SeriesName;
                existing.SeriesIndex = b.SeriesIndex;
                existing.Language = b.Language;
                existing.PublishedYear = b.PublishedYear;
                existing.HasFile = b.HasFile;
                existing.FileSha256 = b.FileSha256;
                existing.FileName = b.FileName;
                existing.FileFormat = b.FileFormat;
                existing.FileSizeBytes = b.FileSizeBytes;
                existing.CoverSha256 = b.CoverSha256;
                if (!string.IsNullOrWhiteSpace(b.CoverSha256) && File.Exists(P2pCoverPath(b.CoverSha256)))
                    existing.HasLocalCover = true;
                existing.SourceNodeId = b.SourceNodeId;
                existing.SourcePeerName = b.SourcePeerName;
                existing.UpdatedAt = incomingUpdated;
                existing.IsDeleted = b.IsDeleted;

                // Aynı SHA-256 zaten yerel diskte varsa otomatik bağla.
                if (existing.HasFile && !string.IsNullOrWhiteSpace(existing.FileSha256) && existing.LocalDigitalFileId is null)
                {
                    var localDf = await _db.DigitalFiles.AsNoTracking()
                        .Include(f => f.Edition)
                        .FirstOrDefaultAsync(f => f.Sha256 == existing.FileSha256, ct);
                    if (localDf is not null)
                    {
                        existing.LocalDigitalFileId = localDf.Id;
                        existing.LocalWorkId ??= localDf.Edition?.WorkId;
                    }
                }
            }
        }

        if (allowedSenderPermissions.HasFlag(P2pPermissions.PostSocial))
        {
            foreach (var m in members)
            {
                var seenAt = DateTimeOffset.FromUnixTimeMilliseconds(m.LastSeenAtUnixMs);
                var existing = await _db.SharedSpaceMembers
                    .FirstOrDefaultAsync(x => x.SharedSpaceId == space.Id && x.UserPublicKey == m.UserPublicKey, ct);
                if (existing is not null && existing.LastSeenAt >= seenAt) continue;

                if (existing is null)
                {
                    _db.SharedSpaceMembers.Add(new SharedSpaceMember
                    {
                        SharedSpaceId = space.Id,
                        UserPublicKey = m.UserPublicKey,
                        Fingerprint = m.Fingerprint,
                        DisplayName = m.DisplayName,
                        Bio = m.Bio,
                        Permissions = m.Permissions,
                        LastSeenAt = seenAt
                    });
                }
                else
                {
                    existing.DisplayName = m.DisplayName;
                    existing.Bio = m.Bio;
                    existing.Permissions = m.Permissions;
                    existing.LastSeenAt = seenAt;
                }
            }

            foreach (var e in socialEntries)
            {
                // Taşınabilir sosyal kayıt kullanıcı açık anahtarıyla doğrulanır.
                if (!string.IsNullOrWhiteSpace(e.Signature))
                {
                    var canonical = P2pCrypto.SocialEntryCanonical(
                        e.EntryUid, e.UserPublicKey, e.BookTitle, e.BookAuthors, e.BookIsbn,
                        e.Status, e.Rating, e.Review, e.HasSpoilers, e.UpdatedAtUnixMs);
                    if (!P2pCrypto.Verify(e.UserPublicKey, canonical, e.Signature))
                        continue;
                }

                var updatedAt = DateTimeOffset.FromUnixTimeMilliseconds(e.UpdatedAtUnixMs);
                var existing = await _db.SharedSpaceSocialEntries
                    .FirstOrDefaultAsync(x => x.SharedSpaceId == space.Id && x.EntryUid == e.EntryUid, ct);
                if (existing is not null && existing.UpdatedAt >= updatedAt) continue;

                if (existing is null)
                {
                    existing = new SharedSpaceSocialEntry
                    {
                        SharedSpaceId = space.Id,
                        EntryUid = e.EntryUid,
                        UserPublicKey = e.UserPublicKey,
                        UserDisplayName = e.UserDisplayName,
                        BookTitle = e.BookTitle
                    };
                    _db.SharedSpaceSocialEntries.Add(existing);
                }

                existing.UserDisplayName = e.UserDisplayName;
                existing.BookTitle = e.BookTitle;
                existing.BookAuthors = e.BookAuthors;
                existing.BookIsbn = e.BookIsbn;
                existing.SharedBookUid = e.SharedBookUid;
                existing.Status = e.Status;
                existing.Rating = e.Rating;
                existing.Review = e.Review;
                existing.HasSpoilers = e.HasSpoilers;
                existing.UpdatedAt = updatedAt;
                existing.Signature = e.Signature;
            }
        }

        // Peer Exchange (PEX)
        foreach (var p in peers)
        {
            if (string.Equals(p.NodeId, myNodeId, StringComparison.Ordinal)) continue;
            var normalized = NormalizeEndpointUrl(p.EndpointUrl);
            if (normalized is null) continue;
            var exists = await _db.SpacePeers.AnyAsync(x => x.SharedSpaceId == space.Id && x.EndpointUrl == normalized, ct);
            if (!exists)
            {
                _db.SpacePeers.Add(new SpacePeer
                {
                    SharedSpaceId = space.Id,
                    NodeId = p.NodeId,
                    DisplayName = p.DisplayName,
                    EndpointUrl = normalized,
                    IsLan = p.IsLan,
                    LastSeenAt = now
                });
            }
        }
    }

    private async Task<P2pSyncRequest> BuildSyncRequestAsync(SharedSpace space, string nodeId, string displayName, CancellationToken ct)
    {
        var (books, members, social, peers) = await LoadWireDataAsync(space.Id, ct);
        return new P2pSyncRequest(nodeId, displayName, null, books, members, social, peers);
    }

    private async Task<P2pSyncResponse> BuildSyncResponseAsync(SharedSpace space, CancellationToken ct)
    {
        var (books, members, social, peers) = await LoadWireDataAsync(space.Id, ct);
        return new P2pSyncResponse(GetNodeId(), space.Name, space.Description, books, members, social, peers);
    }

    private async Task<(List<P2pBookWire>, List<P2pMemberWire>, List<P2pSocialEntryWire>, List<P2pPeerHintWire>)> LoadWireDataAsync(
        int spaceId, CancellationToken ct)
    {
        var books = await _db.SharedSpaceBooks.AsNoTracking()
            .Where(b => b.SharedSpaceId == spaceId)
            .Select(b => new P2pBookWire(
                b.BookUid, b.Title, b.Subtitle, b.Authors, b.Isbn, b.Description, b.CategoryName,
                b.SeriesName, b.SeriesIndex, b.Language, b.PublishedYear, b.HasFile, b.FileSha256,
                b.FileName, b.FileFormat, b.FileSizeBytes, b.CoverSha256, b.SourceNodeId,
                b.SourcePeerName, b.UpdatedAt.ToUnixTimeMilliseconds(), b.IsDeleted))
            .ToListAsync(ct);

        var members = await _db.SharedSpaceMembers.AsNoTracking()
            .Where(m => m.SharedSpaceId == spaceId)
            .Select(m => new P2pMemberWire(
                m.UserPublicKey, m.Fingerprint, m.DisplayName, m.Bio, m.Permissions, m.LastSeenAt.ToUnixTimeMilliseconds()))
            .ToListAsync(ct);

        var social = await _db.SharedSpaceSocialEntries.AsNoTracking()
            .Where(e => e.SharedSpaceId == spaceId)
            .Select(e => new P2pSocialEntryWire(
                e.EntryUid, e.UserPublicKey, e.UserDisplayName, e.BookTitle, e.BookAuthors,
                e.BookIsbn, e.SharedBookUid, e.Status, e.Rating, e.Review, e.HasSpoilers,
                e.UpdatedAt.ToUnixTimeMilliseconds(), e.Signature))
            .ToListAsync(ct);

        var peers = await _db.SpacePeers.AsNoTracking()
            .Where(p => p.SharedSpaceId == spaceId)
            .Select(p => new P2pPeerHintWire(p.NodeId, p.DisplayName, p.EndpointUrl, p.IsLan))
            .ToListAsync(ct);

        return (books, members, social, peers);
    }

    public static string? NormalizeEndpointUrl(string raw)
    {
        var s = raw.Trim().TrimEnd('/');
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is not ("http" or "https")) return null;
        if (string.IsNullOrWhiteSpace(uri.Host)) return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }

    private static bool IsPrivateHost(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        var h = uri.Host;
        return h is "localhost" or "127.0.0.1"
               || h.StartsWith("192.168.", StringComparison.Ordinal)
               || h.StartsWith("10.", StringComparison.Ordinal)
               || h.StartsWith("172.16.", StringComparison.Ordinal);
    }
}
