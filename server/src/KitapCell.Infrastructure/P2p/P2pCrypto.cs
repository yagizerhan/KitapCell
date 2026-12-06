using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KitapCell.Domain;

namespace KitapCell.Infrastructure.P2p;

public sealed record P2pKeyPair(string PublicKey, string PrivateKey);

public sealed record P2pGrantPayload(
    string SpaceKey,
    P2pPermissions Permissions,
    long IssuedAtUnix,
    long? ExpiresAtUnix,
    string Signature);

public sealed record P2pInvitePayload(
    int Version,
    string SpaceKey,
    string SpaceSecret,
    string SpaceName,
    string? Description,
    string GrantToken,
    string[] BootstrapPeers,
    string[]? RelayUrls = null);

/// <summary>
/// Merkezi sunucusuz P2P ortak kütüphaneler için kriptografi yardımcıları:
/// ECDSA P-256 kimlik/imza, SHA-256 konu özeti ve HMAC-SHA256 eş istek doğrulaması.
/// </summary>
public static class P2pCrypto
{
    public const string InvitePrefix = "KCP2P-1-";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static P2pKeyPair GenerateKeyPair()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new P2pKeyPair(
            ToBase64Url(ecdsa.ExportSubjectPublicKeyInfo()),
            ToBase64Url(ecdsa.ExportPkcs8PrivateKey()));
    }

    public static string GenerateSecret() => ToBase64Url(RandomNumberGenerator.GetBytes(32));

    public static string ComputeTopicHash(string spaceSecret)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"kitapcell-p2p-topic:{spaceSecret}"));
        return Convert.ToHexStringLower(bytes);
    }

    public static string ComputeFingerprint(string publicKey)
    {
        var hex = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(publicKey)));
        return $"KC-{hex[..4]}-{hex[4..8]}";
    }

    public static string Sign(string privateKeyBase64Url, string payload)
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(FromBase64Url(privateKeyBase64Url), out _);
        var sig = ecdsa.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256);
        return ToBase64Url(sig);
    }

    public static bool Verify(string publicKeyBase64Url, string payload, string signatureBase64Url)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(FromBase64Url(publicKeyBase64Url), out _);
            return ecdsa.VerifyData(Encoding.UTF8.GetBytes(payload), FromBase64Url(signatureBase64Url), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    private static string GrantCanonical(string spaceKey, P2pPermissions permissions, long issuedAtUnix, long? expiresAtUnix) =>
        $"grant:v1:{spaceKey}:{(int)permissions}:{issuedAtUnix}:{expiresAtUnix?.ToString() ?? "0"}";

    public static string CreateGrantToken(
        string spaceKey,
        string adminPrivateKey,
        P2pPermissions permissions,
        DateTimeOffset issuedAt,
        DateTimeOffset? expiresAt)
    {
        var issuedUnix = issuedAt.ToUnixTimeSeconds();
        var expUnix = expiresAt?.ToUnixTimeSeconds();
        var sig = Sign(adminPrivateKey, GrantCanonical(spaceKey, permissions, issuedUnix, expUnix));
        var payload = new P2pGrantPayload(spaceKey, permissions, issuedUnix, expUnix, sig);
        return ToBase64Url(JsonSerializer.SerializeToUtf8Bytes(payload, Json));
    }

    public static P2pGrantPayload? VerifyGrantToken(string grantToken, string expectedSpaceKey, DateTimeOffset now)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<P2pGrantPayload>(FromBase64Url(grantToken), Json);
            if (payload is null || !string.Equals(payload.SpaceKey, expectedSpaceKey, StringComparison.Ordinal))
                return null;
            if (payload.ExpiresAtUnix is long exp && now.ToUnixTimeSeconds() > exp)
                return null;
            var ok = Verify(payload.SpaceKey,
                GrantCanonical(payload.SpaceKey, payload.Permissions, payload.IssuedAtUnix, payload.ExpiresAtUnix),
                payload.Signature);
            return ok ? payload : null;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    public static string EncodeInvite(P2pInvitePayload invite) =>
        InvitePrefix + ToBase64Url(JsonSerializer.SerializeToUtf8Bytes(invite, Json));

    public static (P2pInvitePayload Invite, P2pGrantPayload Grant)? ParseAndVerifyInvite(string rawCode, DateTimeOffset now)
    {
        var trimmed = rawCode.Trim();
        if (!trimmed.StartsWith(InvitePrefix, StringComparison.Ordinal))
            return null;
        try
        {
            var payloadBytes = FromBase64Url(trimmed[InvitePrefix.Length..]);
            var invite = JsonSerializer.Deserialize<P2pInvitePayload>(payloadBytes, Json);
            if (invite is null || invite.Version != 1 || string.IsNullOrWhiteSpace(invite.SpaceKey)
                || string.IsNullOrWhiteSpace(invite.SpaceSecret) || string.IsNullOrWhiteSpace(invite.GrantToken))
                return null;
            var grant = VerifyGrantToken(invite.GrantToken, invite.SpaceKey, now);
            if (grant is null) return null;
            return (invite, grant);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    public static string ComputeRequestHmac(string spaceSecret, string method, string path, long timestampUnix, string grantToken)
    {
        var key = FromBase64Url(spaceSecret);
        var data = Encoding.UTF8.GetBytes($"{method.ToUpperInvariant()}|{path}|{timestampUnix}|{grantToken}");
        return ToBase64Url(HMACSHA256.HashData(key, data));
    }

    public static bool VerifyRequestHmac(
        string spaceSecret,
        string method,
        string path,
        long timestampUnix,
        string grantToken,
        string providedHmac,
        DateTimeOffset now)
    {
        if (Math.Abs(now.ToUnixTimeSeconds() - timestampUnix) > 300)
            return false;
        try
        {
            var expected = FromBase64Url(ComputeRequestHmac(spaceSecret, method, path, timestampUnix, grantToken));
            var actual = FromBase64Url(providedHmac);
            return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static string SocialEntryCanonical(
        string entryUid,
        string userPublicKey,
        string bookTitle,
        string bookAuthors,
        string? bookIsbn,
        ReadingStatus status,
        int? rating,
        string? review,
        bool hasSpoilers,
        long updatedAtUnixMs) =>
        $"social:v1:{entryUid}|{userPublicKey}|{bookTitle}|{bookAuthors}|{bookIsbn ?? ""}|{(int)status}|{rating?.ToString() ?? ""}|{review ?? ""}|{(hasSpoilers ? 1 : 0)}|{updatedAtUnixMs}";

    public static byte[] EncryptAesGcm(string spaceSecret, byte[] plaintext)
    {
        var key = FromBase64Url(spaceSecret);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        var output = new byte[12 + 16 + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, output, 0, 12);
        Buffer.BlockCopy(tag, 0, output, 12, 16);
        Buffer.BlockCopy(ciphertext, 0, output, 28, ciphertext.Length);
        return output;
    }

    public static byte[]? DecryptAesGcm(string spaceSecret, byte[] combined)
    {
        if (combined.Length < 28) return null;
        try
        {
            var key = FromBase64Url(spaceSecret);
            var nonce = combined.AsSpan(0, 12);
            var tag = combined.AsSpan(12, 16);
            var ciphertext = combined.AsSpan(28);
            var plaintext = new byte[ciphertext.Length];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            return plaintext;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    public static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromBase64Url(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        var pad = (4 - s.Length % 4) % 4;
        return Convert.FromBase64String(s + new string('=', pad));
    }
}
