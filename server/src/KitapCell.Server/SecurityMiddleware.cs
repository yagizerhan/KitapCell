namespace KitapCell.Server;

/// <summary>Tarayıcı güvenlik başlıkları ve CSRF koruması.</summary>
public static class SecurityMiddleware
{
    public const string CsrfHeader = "X-KitapCell";

    // Her şey kendi sunucumuzdan. Kapak önizlemesi (ISBN araması) dış görsel gösterebildiği için img-src https.
    // foliate-js EPUB bölümlerini blob: iframe'lerinde açar; PDF.js görüntü çözücüleri WebAssembly kullanır.
    private const string Csp =
        "default-src 'self'; " +
        "script-src 'self' 'wasm-unsafe-eval'; " +
        "style-src 'self' 'unsafe-inline' blob:; " +
        "img-src 'self' data: blob: https:; " +
        "font-src 'self' data: blob:; " +
        "connect-src 'self' blob: data:; " +
        "frame-src 'self' blob:; " +
        "worker-src 'self' blob:; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";

    public static IApplicationBuilder UseKitapCellSecurity(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["Referrer-Policy"] = "same-origin";
        h["X-Frame-Options"] = "SAMEORIGIN";
        h["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=()";
        h["Content-Security-Policy"] = Csp;
        h["Cross-Origin-Opener-Policy"] = "same-origin";

        // CSRF: veriyi değiştiren API isteklerinde özel başlık şart. Başka bir site bu başlığı
        // CORS ön kontrolünden geçmeden ekleyemez (SameSite=Lax çereze ek ikinci katman).
        var path = ctx.Request.Path;
        if (path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method)
            && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method)
            && !ctx.Request.Headers.ContainsKey(CsrfHeader))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new { title = "İstek reddedildi (CSRF başlığı eksik).", status = 403 },
                options: null, contentType: "application/problem+json");
            return;
        }

        await next();
    });
}
