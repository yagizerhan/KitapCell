using System.Security.Claims;
using KitapCell.Domain;
using KitapCell.Infrastructure.P2p;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace KitapCell.Server.Endpoints;

/// <summary>
/// P2P ortak kütüphaneler: kullanıcı yönetim uçları (/api/v1/p2p/…) ve eşler arası
/// kriptografik senkronizasyon / dosya aktarımı protokolü (/p2p/v1/…).
/// </summary>
public static class P2pEndpoints
{
    public static void MapP2pEndpoints(this RouteGroupBuilder api, WebApplication app)
    {
        // ── Kullanıcı / Yönetici Yönetim API'si ──────────────────────────────
        var g = api.MapGroup("/p2p").WithTags("P2P Ortak Kütüphaneler").RequireAuthorization();

        g.MapGet("/profile", async (ClaimsPrincipal user, P2pSyncService p2p, CancellationToken ct) =>
            Results.Ok(await p2p.GetProfileDtoAsync(user.UserId()!.Value, ct)));

        g.MapPut("/profile", async (UpdateP2pProfileInput body, ClaimsPrincipal user, P2pSyncService p2p, CancellationToken ct) =>
        {
            try { return Results.Ok(await p2p.UpdateProfileAsync(user.UserId()!.Value, body, ct)); }
            catch (ArgumentException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
        });

        g.MapGet("/spaces", async (P2pSyncService p2p, CancellationToken ct) =>
            Results.Ok(await p2p.ListSpacesAsync(ct)));

        g.MapPost("/spaces", async (CreateSpaceInput body, ClaimsPrincipal user, P2pSyncService p2p, CancellationToken ct) =>
        {
            try
            {
                var created = await p2p.CreateSpaceAsync(user.UserId()!.Value, body, ct);
                return Results.Created($"/api/v1/p2p/spaces/{created.Id}", created);
            }
            catch (ArgumentException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
        }).Audited("p2p.space.create");

        g.MapPost("/spaces/join", async (JoinSpaceInput body, ClaimsPrincipal user, P2pSyncService p2p, CancellationToken ct) =>
        {
            try
            {
                var joined = await p2p.JoinSpaceAsync(user.UserId()!.Value, body, ct);
                return Results.Ok(joined);
            }
            catch (ArgumentException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
        }).Audited("p2p.space.join");

        g.MapGet("/spaces/{id:int}", async (int id, P2pSyncService p2p, CancellationToken ct) =>
        {
            var detail = await p2p.GetSpaceDetailAsync(id, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        });

        g.MapPatch("/spaces/{id:int}", async (int id, UpdateSpaceInput body, P2pSyncService p2p, CancellationToken ct) =>
        {
            try
            {
                await p2p.UpdateSpaceAsync(id, body, ct);
                return Results.NoContent();
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        g.MapDelete("/spaces/{id:int}", async (int id, P2pSyncService p2p, CancellationToken ct) =>
        {
            try
            {
                await p2p.DeleteSpaceAsync(id, ct);
                return Results.NoContent();
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        }).Audited("p2p.space.delete");

        g.MapPost("/spaces/{id:int}/invites", async (int id, CreateInviteInput body, ClaimsPrincipal user, IServer server, P2pSyncService p2p, CancellationToken ct) =>
        {
            try
            {
                var endpoints = DiscoverLanEndpoints(server);
                var invite = await p2p.CreateInviteAsync(id, user.UserId()!.Value, body, endpoints, ct);
                return Results.Created($"/api/v1/p2p/spaces/{id}/invites/{invite.Id}", invite);
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (UnauthorizedAccessException ex) { return Results.Problem(title: ex.Message, statusCode: 403); }
        }).Audited("p2p.invite.create");

        g.MapDelete("/spaces/{id:int}/invites/{inviteId:int}", async (int id, int inviteId, P2pSyncService p2p, CancellationToken ct) =>
        {
            try
            {
                await p2p.RevokeInviteAsync(id, inviteId, ct);
                return Results.NoContent();
            }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        g.MapPost("/spaces/{id:int}/peers", async (int id, AddPeerInput body, P2pSyncService p2p, CancellationToken ct) =>
        {
            try { return Results.Ok(await p2p.AddPeerAsync(id, body, ct)); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (ArgumentException ex) { return Results.Problem(title: ex.Message, statusCode: 400); }
        });

        g.MapPost("/spaces/{id:int}/sync", async (int id, ClaimsPrincipal user, P2pSyncService p2p, CancellationToken ct) =>
        {
            try { return Results.Ok(await p2p.SyncSpaceAsync(id, user.UserId(), ct)); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
        });

        g.MapPost("/spaces/{id:int}/publish-work", async (int id, PublishWorkInput body, ClaimsPrincipal user, P2pSyncService p2p, CancellationToken ct) =>
        {
            try { return Results.Ok(await p2p.PublishLocalWorkAsync(id, user.UserId()!.Value, body, ct)); }
            catch (KeyNotFoundException ex) { return Results.Problem(title: ex.Message, statusCode: 404); }
            catch (UnauthorizedAccessException ex) { return Results.Problem(title: ex.Message, statusCode: 403); }
        });

        g.MapPost("/spaces/{id:int}/books/{bookId:int}/download", async (int id, int bookId, P2pSyncService p2p, CancellationToken ct) =>
        {
            try { return Results.Ok(await p2p.DownloadBookFileAsync(id, bookId, ct)); }
            catch (KeyNotFoundException ex) { return Results.Problem(title: ex.Message, statusCode: 404); }
            catch (UnauthorizedAccessException ex) { return Results.Problem(title: ex.Message, statusCode: 403); }
            catch (InvalidOperationException ex) { return Results.Problem(title: ex.Message, statusCode: 422); }
        });

        g.MapPost("/spaces/{id:int}/download-all", async (int id, P2pSyncService p2p, CancellationToken ct) =>
        {
            try { return Results.Ok(await p2p.DownloadAllFilesAsync(id, ct)); }
            catch (KeyNotFoundException) { return Results.NotFound(); }
            catch (UnauthorizedAccessException ex) { return Results.Problem(title: ex.Message, statusCode: 403); }
        });

        g.MapGet("/spaces/{id:int}/covers/{sha256}", async (int id, string sha256, P2pSyncService p2p, CancellationToken ct) =>
        {
            var path = await p2p.ResolveSharedCoverPathAsync(id, sha256, ct);
            return path is null ? Results.NotFound() : Results.File(path, "image/jpeg");
        });

        // ── Eşler Arası (Peer-to-Peer) Wire Protokolü ────────────────────────
        // Çerez/CSRF yerine kriptografik SpaceSecret HMAC-SHA256 + yönetici imzalı GrantToken ile doğrulanır.
        var wire = app.MapGroup("/p2p/v1").WithTags("P2P Protokolü");

        wire.MapPost("/spaces/{topicHash}/sync", async (string topicHash, P2pSyncRequest body, HttpRequest req, P2pSyncService p2p, CancellationToken ct) =>
        {
            var path = $"/p2p/v1/spaces/{topicHash}/sync";
            var auth = await p2p.AuthenticatePeerRequestAsync(
                topicHash, "POST", path,
                req.Headers["X-KC-Timestamp"], req.Headers["X-KC-Grant"], req.Headers["X-KC-Auth"], ct);
            if (auth is null) return Results.Unauthorized();
            if (!auth.Value.Grant.Permissions.HasFlag(P2pPermissions.ViewCatalog))
                return Results.Forbid();

            var response = await p2p.HandleIncomingSyncAsync(auth.Value.Space, auth.Value.Grant, body, ct);
            return Results.Ok(response);
        });

        wire.MapGet("/spaces/{topicHash}/covers/{sha256}", async (string topicHash, string sha256, HttpRequest req, P2pSyncService p2p, CancellationToken ct) =>
        {
            var path = $"/p2p/v1/spaces/{topicHash}/covers/{sha256}";
            var auth = await p2p.AuthenticatePeerRequestAsync(
                topicHash, "GET", path,
                req.Headers["X-KC-Timestamp"], req.Headers["X-KC-Grant"], req.Headers["X-KC-Auth"], ct);
            if (auth is null) return Results.Unauthorized();
            if (!auth.Value.Grant.Permissions.HasFlag(P2pPermissions.ViewCatalog))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var coverPath = await p2p.ResolveSharedCoverPathAsync(auth.Value.Space.Id, sha256, ct);
            return coverPath is null ? Results.NotFound() : Results.File(coverPath, "image/jpeg");
        });

        wire.MapGet("/spaces/{topicHash}/blobs/{sha256}", async (string topicHash, string sha256, HttpRequest req, P2pSyncService p2p, CancellationToken ct) =>
        {
            var path = $"/p2p/v1/spaces/{topicHash}/blobs/{sha256}";
            var auth = await p2p.AuthenticatePeerRequestAsync(
                topicHash, "GET", path,
                req.Headers["X-KC-Timestamp"], req.Headers["X-KC-Grant"], req.Headers["X-KC-Auth"], ct);
            if (auth is null) return Results.Unauthorized();
            if (!auth.Value.Grant.Permissions.HasFlag(P2pPermissions.DownloadFiles))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var filePath = await p2p.ResolveSharedBlobPathAsync(auth.Value.Space.Id, sha256, ct);
            if (filePath is null) return Results.NotFound();

            return Results.File(filePath, "application/octet-stream", enableRangeProcessing: true);
        });

        // CGNAT arkasındaki düğümler için kör (E2EE) WebSocket relay uç noktası.
        wire.Map("/relay/{topicHash}", async (string topicHash, HttpContext ctx, P2pRelayHub hub) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            var nodeId = ctx.Request.Query["nodeId"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(nodeId) || nodeId.Length > 128 || string.IsNullOrWhiteSpace(topicHash) || topicHash.Length > 128)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            await hub.HandleWebSocketAsync(topicHash, nodeId, ws, ctx.RequestAborted);
        });
    }

    private static List<string> DiscoverLanEndpoints(IServer server)
    {
        var listening = server.Features.Get<IServerAddressesFeature>()?.Addresses.ToList() ?? [];
        var bound = listening
            .Select(a => Uri.TryCreate(a.Replace("+", "0.0.0.0").Replace("*", "0.0.0.0").Replace("[::]", "0.0.0.0"), UriKind.Absolute, out var u) ? u : null)
            .Where(u => u is not null)
            .Select(u => u!)
            .ToList();

        var urls = new List<string>();
        foreach (var u in bound)
        {
            if (u.Host is "0.0.0.0")
            {
                foreach (var ip in NetworkEndpoints.LanAddresses())
                    urls.Add($"{u.Scheme}://{ip}:{u.Port}");
            }
            else if (u.Host is not ("127.0.0.1" or "localhost"))
            {
                urls.Add(u.GetLeftPart(UriPartial.Authority));
            }
        }
        return urls.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
