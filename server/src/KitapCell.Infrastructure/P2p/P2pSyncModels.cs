using KitapCell.Domain;

namespace KitapCell.Infrastructure.P2p;

// ── Wire protocol DTOs (/p2p/v1/...) ─────────────────────────────────────────

public sealed record P2pSyncRequest(
    string SenderNodeId,
    string SenderDisplayName,
    string? SenderEndpointUrl,
    List<P2pBookWire> Books,
    List<P2pMemberWire> Members,
    List<P2pSocialEntryWire> SocialEntries,
    List<P2pPeerHintWire> Peers);

public sealed record P2pSyncResponse(
    string NodeId,
    string SpaceName,
    string? SpaceDescription,
    List<P2pBookWire> Books,
    List<P2pMemberWire> Members,
    List<P2pSocialEntryWire> SocialEntries,
    List<P2pPeerHintWire> Peers);

public sealed record P2pBookWire(
    string BookUid,
    string Title,
    string? Subtitle,
    string Authors,
    string? Isbn,
    string? Description,
    string? CategoryName,
    string? SeriesName,
    decimal? SeriesIndex,
    string Language,
    int? PublishedYear,
    bool HasFile,
    string? FileSha256,
    string? FileName,
    FileFormat? FileFormat,
    long? FileSizeBytes,
    string? CoverSha256,
    string SourceNodeId,
    string? SourcePeerName,
    long UpdatedAtUnixMs,
    bool IsDeleted);

public sealed record P2pMemberWire(
    string UserPublicKey,
    string Fingerprint,
    string DisplayName,
    string? Bio,
    P2pPermissions Permissions,
    long LastSeenAtUnixMs);

public sealed record P2pSocialEntryWire(
    string EntryUid,
    string UserPublicKey,
    string UserDisplayName,
    string BookTitle,
    string BookAuthors,
    string? BookIsbn,
    string? SharedBookUid,
    ReadingStatus Status,
    int? Rating,
    string? Review,
    bool HasSpoilers,
    long UpdatedAtUnixMs,
    string? Signature);

public sealed record P2pPeerHintWire(
    string NodeId,
    string? DisplayName,
    string EndpointUrl,
    bool IsLan);

// ── Management API DTOs (/api/v1/p2p/...) ────────────────────────────────────

public sealed record P2pProfileDto(
    string PublicKey,
    string Fingerprint,
    string DisplayName,
    string? Bio,
    bool ShareSocialByDefault,
    string NodeId);

public sealed record UpdateP2pProfileInput(string DisplayName, string? Bio, bool ShareSocialByDefault);

public sealed record CreateSpaceInput(
    string Name,
    string? Description,
    bool SyncMySocial = true,
    bool KeepAllFilesOffline = false,
    bool SyncCovers = true,
    string[]? RelayUrls = null);

public sealed record UpdateSpaceInput(
    string? Name,
    string? Description,
    bool? KeepAllFilesOffline,
    bool? SyncMySocial,
    bool? SyncCovers = null,
    string[]? RelayUrls = null);

public sealed record JoinSpaceInput(string InviteCode, string? PeerUrl = null, bool DownloadCovers = true);

public sealed record CreateInviteInput(
    string Label,
    bool ViewCatalog = true,
    bool DownloadFiles = true,
    bool PostSocial = true,
    bool ManageBooks = false,
    bool Admin = false,
    int? ExpiresInDays = null,
    string? PublicEndpointUrl = null,
    string[]? RelayUrls = null);

public sealed record AddPeerInput(string EndpointUrl, string? DisplayName = null);

public sealed record PublishWorkInput(int WorkId, bool IncludeFile = true);

public sealed record SharedSpaceSummaryDto(
    int Id,
    string Name,
    string? Description,
    string TopicHash,
    P2pPermissions MyPermissions,
    bool IsAdmin,
    bool KeepAllFilesOffline,
    bool SyncMySocial,
    bool SyncCovers,
    int BookCount,
    int DownloadedBookCount,
    int MemberCount,
    int SocialCount,
    int PeerCount,
    int RelayCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSyncedAt);

public sealed record SharedSpaceDetailDto(
    int Id,
    string Name,
    string? Description,
    string SpaceKey,
    string TopicHash,
    P2pPermissions MyPermissions,
    bool IsAdmin,
    bool KeepAllFilesOffline,
    bool SyncMySocial,
    bool SyncCovers,
    List<string> RelayUrls,
    int ConnectedRelays,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSyncedAt,
    List<SharedSpaceBookDto> Books,
    List<SharedSpaceMemberDto> Members,
    List<SharedSpaceSocialDto> SocialEntries,
    List<SpacePeerDto> Peers,
    List<SpaceInviteDto> Invites);

public sealed record SharedSpaceBookDto(
    int Id,
    string BookUid,
    string Title,
    string? Subtitle,
    string Authors,
    string? Isbn,
    string? Description,
    string? CategoryName,
    string? SeriesName,
    decimal? SeriesIndex,
    string Language,
    int? PublishedYear,
    bool HasFile,
    string? FileSha256,
    string? FileName,
    string? FileFormat,
    long? FileSizeBytes,
    string? CoverSha256,
    bool HasLocalCover,
    int? LocalWorkId,
    int? LocalDigitalFileId,
    bool IsDownloaded,
    string? SourcePeerName,
    DateTimeOffset UpdatedAt);

public sealed record SharedSpaceMemberDto(
    int Id,
    string UserPublicKey,
    string Fingerprint,
    string DisplayName,
    string? Bio,
    P2pPermissions Permissions,
    DateTimeOffset LastSeenAt);

public sealed record SharedSpaceSocialDto(
    int Id,
    string EntryUid,
    string UserPublicKey,
    string UserDisplayName,
    string BookTitle,
    string BookAuthors,
    string? BookIsbn,
    string? SharedBookUid,
    ReadingStatus Status,
    int? Rating,
    string? Review,
    bool HasSpoilers,
    DateTimeOffset UpdatedAt);

public sealed record SpacePeerDto(
    int Id,
    string NodeId,
    string? DisplayName,
    string EndpointUrl,
    bool IsLan,
    DateTimeOffset LastSeenAt,
    DateTimeOffset? LastSyncAt,
    string? LastError,
    int KnownBookCount);

public sealed record SpaceInviteDto(
    int Id,
    string Label,
    P2pPermissions Permissions,
    string Code,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt);

public sealed record SyncSummaryDto(int PeersContacted, int PeersSucceeded, int BooksTotal, int SocialTotal, string? LastError);

public sealed record DownloadFileResultDto(int BookId, int WorkId, int DigitalFileId, string FileName, long SizeBytes);

public sealed record DownloadAllResultDto(int Downloaded, int AlreadyLocal, int Failed);
