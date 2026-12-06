using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The sites that may put the review widget (/embed/review) in a frame, from Embed:AllowedOrigins. The list is empty by
// default and the default lives here, not in appsettings.json: with no origin listed the widget does not exist (its
// address answers 404), so a deployment shows nothing until its operator lists the sites. Each entry must be an exact
// origin, https://host[:port], or http://localhost[:port] for a test: no path, query, user details, wildcard or other
// scheme, at most one closing slash, and no port that is the scheme's default. Anything else is left out and named once
// in the log at startup. Kept origins are lower case, without a trailing slash, each once.
public sealed class EmbedOptions
{
    public const string Section = "Embed:AllowedOrigins";
    public const string PathPrefix = "/embed";

    public EmbedOptions(IReadOnlyList<string> origins) => Origins = origins;

    public IReadOnlyList<string> Origins { get; }

    public bool Enabled => Origins.Count > 0;

    public static bool IsEmbedPath(PathString path) => path.StartsWithSegments(PathPrefix, StringComparison.OrdinalIgnoreCase);

    public static string? Exact(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string text = value.Trim();
        if (text.Contains('*') || text.Any(char.IsWhiteSpace) || text.Any(char.IsControl)) return null;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return null;
        bool localhost = uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
        bool schemeOk = uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && localhost);
        if (!schemeOk || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0) return null;
        string bare = text.EndsWith('/') ? text[..^1] : text;
        if (!bare.Equals(uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)) return null;
        return uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
    }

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
