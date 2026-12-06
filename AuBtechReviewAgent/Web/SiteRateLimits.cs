using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// ASP.NET Core rate limiting for every plain HTTP address of the site, per normalised client address (the address the
// forwarded-headers set-up trusts). The API and MCP addresses keep their own limiter (ApiEndpoints), chained after this
// one, and write their own problem answer. The server itself is not limited: a request from a loopback address, or with
// no address, is a health probe or a test on the machine, not a visitor. A refused request gets 429 with Retry-After; a
// refused live connection gets 429 too, and the browser's reconnect banner offers to try again. Refusals are logged at
// most once a minute per address and kind, so a flood of refusals cannot flood the log, with a short fingerprint of the
// address that is the same within one run of the app and unrelated after a restart, never the address.
//
// The settings are the "Site:Limits" section (SiteLimitOptions); every value has a default, so the section may be left
// out. They are per address: page requests a minute, generous because a class behind one campus address shares it;
// scripts, styles, fonts and images a minute (a first visit loads about fifteen); run downloads a minute (archive,
// references, protocol, main.tex); calls to /health and the other plain-text addresses a minute; new live connections
// (Blazor negotiations) a minute; live connections open at once, since each holds server memory; and the largest
// request body in KB (the API's start is 64 KB; a file upload travels over the live connection). The Metrics page's
// files count as downloads, because they are built from every run on each request. The run downloads
// (WorkspaceDownloads) also name their own policy, which counts per address with the same number as the global limiter.
public class SiteLimitOptions
{
    public int PagesPerMinute { get; set; } = 300;

    public int StaticFilesPerMinute { get; set; } = 1200;

    public int DownloadsPerMinute { get; set; } = 20;

    public int ProbesPerMinute { get; set; } = 30;

    public int ConnectionsPerMinute { get; set; } = 120;

    public int OpenConnectionsPerClient { get; set; } = 50;

    public int MaxRequestBodyKb { get; set; } = 1024;
}

public static partial class SiteRateLimits
{
    public const string Pages = "pages", StaticFiles = "static", Downloads = "downloads", Probes = "probes",
        Negotiations = "negotiate", Connections = "connections", Api = "api";

    public const string DownloadPolicy = "ArchiveDownloadPolicy";

    private static readonly byte[] LogKey = RandomNumberGenerator.GetBytes(32);
    private static readonly ConcurrentDictionary<string, DateTime> LastLogged = new();

    private static readonly HashSet<string> StaticExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".css", ".js", ".mjs", ".map", ".png", ".svg", ".ico", ".jpg", ".jpeg", ".webp", ".gif", ".woff", ".woff2", ".webmanifest", ".txt", ".wasm",
    };

    public static string? Category(PathString path)
    {
        string value = path.Value ?? "/";
        if (path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase)) return Api;
        if (path.StartsWithSegments("/api/workspace", StringComparison.OrdinalIgnoreCase)) return Downloads;
        if (path.StartsWithSegments("/metrics", StringComparison.OrdinalIgnoreCase) && System.IO.Path.HasExtension(value)) return Downloads;
        if (path.StartsWithSegments("/_blazor/negotiate", StringComparison.OrdinalIgnoreCase)) return Negotiations;
        if (path.StartsWithSegments("/_blazor", StringComparison.OrdinalIgnoreCase)) return Connections;
        if (path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/robots.txt", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/sitemap.xml", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/.well-known", StringComparison.OrdinalIgnoreCase)) return Probes;
        if (path.StartsWithSegments("/_framework", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments("/_content", StringComparison.OrdinalIgnoreCase)
            || StaticExtensions.Contains(System.IO.Path.GetExtension(value))) return StaticFiles;
        return Pages;
    }

    public static bool IsExempt(IPAddress? address) => address == null || IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    public static IServiceCollection AddSiteRateLimits(IServiceCollection services, SiteLimitOptions limits)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => Partition(context, limits));
            options.AddPolicy(DownloadPolicy, context => IsExempt(context.Connection.RemoteIpAddress)
                ? RateLimitPartition.GetNoLimiter("server")
                : PerMinute("download-policy:" + RunQuotaService.NormalizeClientAddress(context.Connection.RemoteIpAddress), limits.DownloadsPerMinute));
            options.OnRejected = (context, _) =>
            {
                var http = context.HttpContext;
                string category = Category(http.Request.Path) ?? Pages;
                int seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? (int)Math.Ceiling(retry.TotalSeconds) : 30;
                http.Response.Headers.RetryAfter = Math.Max(1, seconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                LogRefusal(category, http.Connection.RemoteIpAddress);
                return category == Api ? ValueTask.CompletedTask
                    : new ValueTask(http.Response.WriteAsync("Too many requests from your network address. Please wait a minute and try again."));
            };
        });
        return services;
    }

    private static RateLimitPartition<string> Partition(HttpContext context, SiteLimitOptions limits)
    {
        var address = context.Connection.RemoteIpAddress;
        string? category = Category(context.Request.Path);
        if (category is null or Api || IsExempt(address)) return RateLimitPartition.GetNoLimiter("none");
        string key = category + ":" + RunQuotaService.NormalizeClientAddress(address);
        return category switch
        {
            Connections => RateLimitPartition.GetConcurrencyLimiter(key,
                _ => new ConcurrencyLimiterOptions { PermitLimit = Math.Max(1, limits.OpenConnectionsPerClient), QueueLimit = 0 }),
            StaticFiles => PerMinute(key, limits.StaticFilesPerMinute),
            Downloads => PerMinute(key, limits.DownloadsPerMinute),
            Probes => PerMinute(key, limits.ProbesPerMinute),
            Negotiations => PerMinute(key, limits.ConnectionsPerMinute),
            _ => PerMinute(key, limits.PagesPerMinute),
        };
    }

    private static RateLimitPartition<string> PerMinute(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, permits), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });

    public static string Fingerprint(IPAddress? address)
    {
        using var hmac = new HMACSHA256(LogKey);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(RunQuotaService.NormalizeClientAddress(address))))[..10].ToLowerInvariant();
    }

    public static void LogRefusal(string kind, string clientAddress) =>
        LogRefusal(kind, IPAddress.TryParse(clientAddress.Split('/')[0], out var address) ? address : null);

    public static void LogRefusal(string kind, IPAddress? address)
    {
        string fingerprint = Fingerprint(address);
        var now = DateTime.UtcNow;
        string key = kind + ":" + fingerprint;
        if (LastLogged.TryGetValue(key, out var last) && now - last < TimeSpan.FromMinutes(1)) return;
        if (LastLogged.Count > 10_000) LastLogged.Clear();
        LastLogged[key] = now;
        AppLog.For("AuBtechReviewAgent.SiteRateLimits").LogWarning("Refused {Kind} from one address over its limit (fingerprint {Fingerprint}).", kind, fingerprint);
    }
}
