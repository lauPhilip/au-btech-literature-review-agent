using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The rules of one site's robots.txt for this app, read as RFC 9309 says: the group naming our product token
// ("TraceableAI", as OpenSourceHttp.UserAgent sends it) if there is one, otherwise the "*" group, with several groups
// for the same agent combined (2.2.1). Rules before any user-agent line belong to no group, and "Disallow:" with
// nothing means no rule. The longest matching rule wins, and on a tie "allow" wins; a pattern matches from the start of
// the path, "*" matches any run of characters and a final "$" anchors the end. Paths, with their query, are compared
// with percent-escapes decoded, so "/a%20b" and "/a b" are the same path (2.2.2), and /robots.txt itself may always be
// fetched. At most 512 KiB is read; the RFC asks crawlers to read at least 500 KiB. No robots.txt (4xx) allows
// everything; one that could not be read (5xx or no answer) allows nothing, as the RFC says. Crawl-delay is not in the
// RFC but is honoured, since sites that set it ask for exactly the politeness the review owes them. Each set of rules
// says where it comes from, for the reason a page was not fetched.
public sealed class RobotsRules
{
    public const string ProductToken = "TraceableAI";

    public const int MaxLength = 512 * 1024;

    private readonly List<(string Pattern, bool Allow)> _rules;

    private RobotsRules(List<(string, bool)> rules, TimeSpan? crawlDelay, string why)
    {
        _rules = rules;
        CrawlDelay = crawlDelay;
        Why = why;
    }

    public TimeSpan? CrawlDelay { get; }

    public string Why { get; }

    public static RobotsRules AllowAll { get; } = new(new(), null, "no robots.txt");

    public static RobotsRules DisallowAll { get; } = new(new() { ("/", false) }, null, "robots.txt could not be read");

    public static RobotsRules Parse(string text)
    {
        if (text.Length > MaxLength) text = text[..MaxLength];
        var groups = new List<Group>();
        Group? current = null;
        bool lastWasAgent = false;

        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine;
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            string key = line[..colon].Trim().ToLowerInvariant();
            string value = line[(colon + 1)..].Trim();

            if (key == "user-agent")
            {
                if (current == null || !lastWasAgent)
                {
                    current = new Group();
                    groups.Add(current);
                }
                current.Agents.Add(value.ToLowerInvariant());
                lastWasAgent = true;
                continue;
            }
            lastWasAgent = false;
            if (current == null) continue;

            if (key is "allow" or "disallow")
            {
                if (value.Length == 0) continue;
                current.Rules.Add((value, key == "allow"));
            }
            else if (key == "crawl-delay" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) && seconds >= 0)
                current.Delay = TimeSpan.FromSeconds(Math.Min(seconds, 86400));
        }

        string token = ProductToken.ToLowerInvariant();
        var ours = groups.Where(g => g.Agents.Any(a => a == token)).ToList();
        string why = "the site's robots.txt for TraceableAI";
        if (ours.Count == 0)
        {
            ours = groups.Where(g => g.Agents.Contains("*")).ToList();
            why = "the site's robots.txt";
        }
        var delay = ours.Select(g => g.Delay).Where(d => d != null).DefaultIfEmpty(null).Max();
        return new RobotsRules(ours.SelectMany(g => g.Rules).ToList(), delay, why);
    }

    private sealed class Group
    {
        public List<string> Agents { get; } = new();
        public List<(string Pattern, bool Allow)> Rules { get; } = new();
        public TimeSpan? Delay { get; set; }
    }

    public bool Allows(string pathAndQuery)
    {
        if (string.IsNullOrEmpty(pathAndQuery)) pathAndQuery = "/";
        if (pathAndQuery.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase)) return true;
        int best = -1;
        bool allow = true;
        foreach (var (pattern, isAllow) in _rules)
        {
            if (!Matches(pattern, pathAndQuery)) continue;
            if (pattern.Length > best || (pattern.Length == best && isAllow))
            {
                best = pattern.Length;
                allow = isAllow;
            }
        }
        return allow;
    }

    public static bool Matches(string pattern, string path)
    {
        bool anchored = pattern.EndsWith('$');
        if (anchored) pattern = pattern[..^1];
        string[] parts = Unescape(pattern).Split('*');
        path = Unescape(path);
        if (!path.StartsWith(parts[0], StringComparison.Ordinal)) return false;
        int at = parts[0].Length;
        for (int i = 1; i < parts.Length; i++)
        {
            if (i == parts.Length - 1 && anchored)
                return path.Length - at >= parts[i].Length && path.EndsWith(parts[i], StringComparison.Ordinal);
            int found = path.IndexOf(parts[i], at, StringComparison.Ordinal);
            if (found < 0) return false;
            at = found + parts[i].Length;
        }
        return !anchored || at == path.Length;
    }

    private static string Unescape(string s)
    {
        try { return Uri.UnescapeDataString(s); }
        catch (UriFormatException) { return s; }
    }
}
