using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The grey literature searches that are built, by their key in the plan (MultivocalGuidelines.GreySearches), and the
// kinds of grey literature each can find (the Kind each source's Parse sets), so the plan can say what it can find
// (#249) and, for each kind it names, which chosen searches can find it, in the order of the form. Backlink snowballing
// follows once sources are included (block E); until then Create returns null for it and it finds nothing. OpenAlex is
// given the OpenSources contact e-mail, which it asks for.
public static class GreySourceCatalog
{
    private static readonly Dictionary<string, Func<string, IGreySource>> Factories = new(StringComparer.Ordinal)
    {
        ["stackexchange"] = _ => new StackExchangeSource(),
        ["github"] = _ => new GitHubSource(),
        ["hackernews"] = _ => new HackerNewsSource(),
        ["openalex-grey"] = email => new OpenAlexGreySource(email),
        ["zenodo"] = _ => new ZenodoSource(),
    };

    private static readonly Dictionary<string, string[]> Kinds = new(StringComparer.Ordinal)
    {
        ["stackexchange"] = new[] { "qa" },
        ["github"] = new[] { "code" },
        ["hackernews"] = new[] { "blogs", "qa" },
        ["openalex-grey"] = new[] { "white-papers", "theses", "documentation" },
        ["zenodo"] = new[] { "white-papers", "theses", "documentation" },
    };

    public static bool IsBuilt(string key) => Factories.ContainsKey(key);

    public static IGreySource? Create(string key, string contactEmail = "") =>
        Factories.TryGetValue(key, out var create) ? create(contactEmail) : null;

    public static IReadOnlyList<string> KindsFoundBy(string search) =>
        IsBuilt(search) && Kinds.TryGetValue(search, out var kinds) ? kinds : Array.Empty<string>();

    public static IReadOnlyList<(string Kind, IReadOnlyList<string> Searches)> Reach(IEnumerable<string> kinds, IEnumerable<string> searches)
    {
        var chosen = searches.ToList();
        return kinds.Select<string, (string, IReadOnlyList<string>)>(kind => (kind, MultivocalGuidelines.GreySearches
            .Where(s => chosen.Contains(s.Key) && KindsFoundBy(s.Key).Contains(kind)).Select(s => s.Key).ToList())).ToList();
    }
}
