using System.Collections.Generic;
using Microsoft.AspNetCore.Http;

namespace AuBtechReviewAgent;

// HTTP security headers for every response. The page loads no third-party scripts (Tailwind is compiled, Mermaid is
// served from wwwroot/lib), so the Content-Security-Policy can allow scripts from this site only. Styles keep
// 'unsafe-inline' because Blazor and Mermaid set style attributes and SVG style elements; no script can run from those.
// In development, dotnet watch's browser refresh connects to another localhost port, so that is allowed there only.
//
// No site may frame an ordinary page, and both frame-ancestors and X-Frame-Options say so. The widget's pages
// (/embed/*) pass the sites listed in Embed:AllowedOrigins, and then only those and this site may frame them:
// frame-ancestors names them and X-Frame-Options is left out, because it cannot say "these sites" (a browser that knows
// frame-ancestors ignores it anyway).
public static class SecurityHeaders
{
    public static string ContentSecurityPolicy(bool isDevelopment, IReadOnlyList<string>? frameAncestors = null) => string.Join("; ", new[]
    {
        "default-src 'self'",
        "script-src 'self'",
        "style-src 'self' 'unsafe-inline'",
        "img-src 'self' data:",
        "font-src 'self'",
        isDevelopment ? "connect-src 'self' ws://localhost:* wss://localhost:* http://localhost:*" : "connect-src 'self'",
        "object-src 'none'",
        "base-uri 'self'",
        "form-action 'self'",
        frameAncestors == null ? "frame-ancestors 'none'" : "frame-ancestors 'self' " + string.Join(' ', frameAncestors),
    });

    public static void Apply(IHeaderDictionary headers, bool isDevelopment, PathString path = default, EmbedOptions? embed = null)
    {
        bool framable = embed is { Enabled: true } && EmbedOptions.IsEmbedPath(path);
        headers["Content-Security-Policy"] = ContentSecurityPolicy(isDevelopment, framable ? embed!.Origins : null);
        headers["X-Content-Type-Options"] = "nosniff";
        if (framable) headers.Remove("X-Frame-Options");
        else headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
    }
}
