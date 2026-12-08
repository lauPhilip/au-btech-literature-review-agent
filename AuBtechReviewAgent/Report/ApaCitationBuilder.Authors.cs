using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The author part of an APA 7 reference: one name, and the list ("A", "A, & B", "A, B, & C"; more than 20 authors gives
// the first 19, "...", and the last). "Jane A. Doe" becomes "Doe, J. A.", "Kefallinos, Dionysios" (OpenAlex sometimes
// gives family, given) becomes "Kefallinos, D.", and a name written surname first with initials, as Scopus ("Liu J.")
// and some repositories ("Gangadharan G R") write it, keeps every word before the initials as the surname. Two capitals
// without dots ("LI") are a surname in capitals, not initials. Initials follow APA 7 (9.8): a hyphenated given name
// keeps its hyphen ("Jean-Paul" gives "J.-P."). Names already in "Doe, J." form and group authors ("PSBC LLM Team") are
// kept as written. Scopus's search answer names the first author alone, so its list ends with "et al." and the
// reference says so instead of passing the paper off as single-authored (#470). Some IEEE records give initials where
// the family name goes ("M, Siddarth", "C M, Harshith"): the initials stand for a family or father's name and the given
// name is the one a reader knows, so such a name is printed whole with its full words first ("Siddarth M."), not
// inverted, and its cite key starts with that word (#1126). A particle (van, von, de, der, di, la) stays with the
// family name ("Niki van Stein" gives "van Stein, N."), a family name in capitals is written in title case ("LIU, P."
// gives "Liu, P."), and a name whose given and family parts are the same text prints once (#1158, #1175). Two authors
// of one work with the same family name and initials get their given name in brackets, as APA 7 (9.8) allows
// ("Glushkov, V. [Vladimir], & Glushkov, V. [Victor]").
public static partial class ApaCitationBuilder
{
    public const string EtAl = "et al.";

    private static readonly Regex InitialsToken = new(@"^(?:\.?\p{Lu}\.?|(?:\p{Lu}\.-?){2,3})$", RegexOptions.Compiled);

    private static readonly HashSet<string> GroupWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Team", "Group", "Consortium", "Collaboration", "Committee", "Initiative", "Project", "Lab", "Labs",
        "Laboratory", "Institute", "University", "Organization", "Organisation", "Association", "Society", "Inc.", "Ltd.",
    };

    private static readonly HashSet<string> Particles = new(StringComparer.Ordinal)
    {
        "van", "von", "de", "der", "den", "del", "della", "di", "da", "du", "la", "le", "dos", "das", "ten", "ter", "zu", "vom",
    };

    public static string FormatAuthor(string rawName)
    {
        string name = CleanText(rawName).Trim(' ', ',', '…');
        if (string.IsNullOrEmpty(name) || name.Trim('.').Length == 0) return "";
        if (name.Equals(EtAl, StringComparison.OrdinalIgnoreCase)) return EtAl;
        if (InitialsFamilyName(name) is { } lead) return lead;
        if (name.Contains(','))
        {
            var sides = name.Split(',', 2);
            string family = sides[0].Trim();
            var given = sides[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (family.Length == 0 || given.Length == 0) return name;
            if (Comparable(family) == Comparable(sides[1])) return FormatAuthor(family);
            int particles = given.Length;
            while (particles > 1 && Particles.Contains(given[particles - 1])) particles--;
            if (particles < given.Length) family = string.Join(" ", given[particles..]) + " " + family;
            return $"{FamilyCase(family)}, {Initials(given[..particles])}";
        }

        var tokens = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 1) return tokens[0];
        if (GroupWords.Contains(tokens[^1])) return name;

        int firstInitial = TrailingInitials(tokens);
        if (firstInitial < tokens.Length)
            return $"{FamilyCase(string.Join(" ", tokens[..firstInitial]))}, {Initials(tokens[firstInitial..])}";

        int familyStart = tokens.Length - 1;
        while (familyStart > 1 && Particles.Contains(tokens[familyStart - 1])) familyStart--;
        return $"{FamilyCase(string.Join(" ", tokens[familyStart..]))}, {Initials(tokens[..familyStart])}";
    }

    private static string FamilyCase(string family)
    {
        if (family.Count(char.IsLetter) < 2 || family.Any(char.IsLower)) return family;
        return Regex.Replace(family.ToLowerInvariant(), @"(^|[\s\-'’])(\p{Ll})",
            m => m.Groups[1].Value + char.ToUpperInvariant(m.Groups[2].Value[0]));
    }

    private static string? GivenName(string rawName)
    {
        string name = CleanText(rawName).Trim(' ', ',', '…');
        var given = name.Contains(',') ? name.Split(',', 2)[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)
            : name.Split(' ', StringSplitOptions.RemoveEmptyEntries).SkipLast(1).ToArray();
        string? first = given.FirstOrDefault(t => !InitialsToken.IsMatch(t) && !Particles.Contains(t));
        return first != null && first.Count(char.IsLetter) > 1 ? first : null;
    }

    public static string? InitialsFamilyName(string rawName)
    {
        string name = CleanText(rawName ?? "").Trim(' ', ',', '…');
        if (!name.Contains(',')) return null;
        var sides = name.Split(',', 2);
        string family = sides[0].Trim();
        var letters = family.Split(new[] { ' ', '.' }, StringSplitOptions.RemoveEmptyEntries);
        if (letters.Length is 0 or > 3 || !letters.All(l => l.Length == 1 && char.IsUpper(l[0]))) return null;
        var given = sides[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var words = given.Where(t => !InitialsToken.IsMatch(t)).ToList();
        if (words.Count == 0) return null;
        return $"{string.Join(" ", words)} {Initials(letters.Concat(given.Where(t => InitialsToken.IsMatch(t))))}";
    }

    public static int TrailingInitials(IReadOnlyList<string> tokens)
    {
        int first = tokens.Count;
        while (first > 0 && InitialsToken.IsMatch(tokens[first - 1])) first--;
        return first == 0 ? tokens.Count : first;
    }

    private static string Initials(IEnumerable<string> given) =>
        string.Join(" ", given.SelectMany(t => t.Replace(".-", "-").Split('.', StringSplitOptions.RemoveEmptyEntries)).Select(t =>
            string.Join("-", t.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(p => char.ToUpperInvariant(p[0]) + "."))));

    public static string FormatAuthorList(IReadOnlyList<string> rawAuthors)
    {
        var formatted = rawAuthors.Select(raw => (raw, apa: FormatAuthor(raw))).Where(a => a.apa.Length > 0).ToList();
        var shared = formatted.GroupBy(a => a.apa).Where(g => g.Count() > 1 && g.Key != EtAl && g.Key.Contains(','))
            .Select(g => g.Key).ToHashSet();
        var authors = formatted
            .Select(a => shared.Contains(a.apa) && GivenName(a.raw) is { } given ? $"{a.apa} [{given}]" : a.apa).ToList();
        bool partial = authors.Remove(EtAl);
        authors.RemoveAll(a => a == EtAl);
        if (authors.Count == 0) return "";
        if (partial) return string.Join(", ", authors) + ", " + EtAl;
        if (authors.Count == 1) return authors[0];
        if (authors.Count > 20)
            return string.Join(", ", authors.Take(19)) + ", . . . " + authors[^1];
        return string.Join(", ", authors.Take(authors.Count - 1)) + ", & " + authors[^1];
    }
}
