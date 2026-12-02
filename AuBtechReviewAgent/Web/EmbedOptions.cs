using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

/// <summary>
/// The sites that may put the review widget (/embed/review) in a frame, from Embed:AllowedOrigins. The list is empty by
/// default and the default lives here, not in appsettings.json: with no origin listed the widget does not exist (its
/// address answers 404), so a deployment shows nothing until its operator lists the sites. Each entry must be an exact
/// origin, https://host[:port], or http://localhost[:port] for a test; anything else is left out and logged once at startup.
/// </summary>
public sealed class EmbedOptions
{
    public const string Section = "Embed:AllowedOrigins";
    public const string PathPrefix = "/embed";

    public EmbedOptions(IReadOnlyList<string> origins) => Origins = origins;

    /// <summary>The listed origins that passed the check, lower case, without a trailing slash, each once.</summary>
    public IReadOnlyList<string> Origins { get; }

    /// <summary>Whether any site may embed the widget; the widget's address answers 404 when not.</summary>
    public bool Enabled => Origins.Count > 0;

    /// <summary>Whether a request path belongs to the widget (/embed and everything under it).</summary>
    public static bool IsEmbedPath(PathString path) => path.StartsWithSegments(PathPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The origin written exactly as https://host[:port] (http only for localhost), or null for anything else: a path, a query, user details, a wildcard, another scheme.</summary>
    public static string? Exact(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string text = value.Trim();
        if (text.Contains('*') || text.Any(char.IsWhiteSpace) || text.Any(char.IsControl)) return null;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return null;
        bool localhost = uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
        bool schemeOk = uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && localhost);
        if (!schemeOk || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0) return null;
        // Only the origin itself, with at most one closing slash: no path, and no port that is the scheme's default.
        string bare = text.EndsWith('/') ? text[..^1] : text;
        if (!bare.Equals(uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)) return null;
        return uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
    }

    /// <summary>Reads the list. An entry that is not an exact origin is left out and named in the log; a listed duplicate counts once.</summary>
    public static EmbedOptions From(IConfiguration configuration, ILogger? log = null)
    {
        var listed = configuration.GetSection(Section).Get<string[]>() ?? Array.Empty<string>();
        var kept = new List<string>();
        foreach (string entry in listed)
        {
            string? origin = Exact(entry);
            if (origin == null)
                log?.LogWarning("{Section} has an entry that is not an exact origin (https://host or https://host:port; http only for localhost), so it is ignored: {Entry}",
                    Section, Clean(entry));
            else if (!kept.Contains(origin)) kept.Add(origin);
        }
        return new EmbedOptions(kept);
    }

    private static string Clean(string? entry)
    {
        string text = new string((entry ?? "").Where(c => !char.IsControl(c)).ToArray());
        return text.Length <= 80 ? text : text[..80] + "...";
    }
}
