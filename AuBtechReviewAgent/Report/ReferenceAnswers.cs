using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AuBtechReviewAgent;

// Reads what one bibliographic service said about one work from its saved answer: Crossref
// (api.crossref.org/works/{doi}), OpenAlex (api.openalex.org/works/doi:{doi}) and the arXiv API
// (export.arxiv.org/api/query?id_list={id}). Pure, so the saved answers of a run can be read again the same way.
// Authors are "Family, Given" when the service gives the parts (Crossref's structured names, so no name order had to be
// guessed), else the name it gives. A chapter's containers run from the series to the book, so its venue is the last
// one (#678); a posted preprint's container is the server, not a venue. Two titles name the same work when they have
// the same words, ignoring case and punctuation, the same letters where one breaks a word with a space ("d iagnostics",
// #1159), or one has a subtitle the other leaves out: a DOI a database gave to
// the wrong record must not bring another work's authors. The DOI the service gives for the work is kept, because
// OpenAlex can answer a preprint's DOI with the merged published version, which is another record (#1193). The
// journal's ISSNs are read too (Crossref "ISSN", OpenAlex's source "issn"), for the SJR quartile (#1142).
public sealed class ReferenceAnswer
{
    public string Service { get; init; } = "";
    public string Title { get; init; } = "";

    public string? Doi { get; init; }

    public List<string> Authors { get; init; } = new();

    public bool StructuredNames { get; init; }

    public string Venue { get; init; } = "";
    public ReferenceDetails Details { get; init; } = new();
}

public static class ReferenceAnswers
{
    public const string Crossref = "Crossref";
    public const string OpenAlex = "OpenAlex";
    public const string Arxiv = "arXiv";

    public static ReferenceAnswer? FromCrossref(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("message", out var m) || m.ValueKind != JsonValueKind.Object) return null;
        var authors = new List<string>();
        bool structured = true;
        if (m.TryGetProperty("author", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var a in list.EnumerateArray())
            {
                string family = Str(a, "family"), given = Str(a, "given"), name = Str(a, "name");
                if (family.Length > 0) authors.Add(given.Length > 0 ? $"{family}, {given}" : family);
                else if (name.Length > 0) { authors.Add(name); structured = false; }
            }
        string type = Str(m, "type");
        bool chapter = type == "book-chapter";
        string? book = chapter ? Null(Last(m, "container-title")) : null;
        return new ReferenceAnswer
        {
            Service = Crossref,
            Title = First(m, "title"),
            Doi = Null(Str(m, "DOI")),
            Authors = authors,
            StructuredNames = structured,
            Venue = type == "posted-content" ? "" : book ?? First(m, "container-title"),
            Details = new ReferenceDetails
            {
                Volume = Null(Str(m, "volume")),
                Issue = Null(Str(m, "issue")),
                Pages = ReferenceDetails.PageRange(Str(m, "page")),
                ArticleNumber = Null(Str(m, "article-number")),
                Publisher = type == "proceedings-article" || chapter ? Null(Str(m, "publisher")) : null,
                Book = book,
                Editors = chapter ? Names(m, "editor") : null,
                Issns = ReferenceDetails.IssnList(Strings(m, "ISSN")),
            },
        };
    }

    public static ReferenceAnswer? FromOpenAlex(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var w = doc.RootElement;
        if (w.ValueKind != JsonValueKind.Object || !w.TryGetProperty("id", out _)) return null;
        var authors = new List<string>();
        if (w.TryGetProperty("authorships", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var a in list.EnumerateArray())
                if (a.TryGetProperty("author", out var author) && Str(author, "display_name") is { Length: > 0 } n) authors.Add(n);
        string venue = "", host = "";
        List<string>? issns = null;
        if (w.TryGetProperty("primary_location", out var loc) && loc.ValueKind == JsonValueKind.Object
            && loc.TryGetProperty("source", out var src) && src.ValueKind == JsonValueKind.Object)
        {
            venue = Str(src, "display_name");
            host = Str(src, "host_organization_name");
            issns = ReferenceDetails.IssnList(Strings(src, "issn").Append(Str(src, "issn_l")));
            if (Str(src, "type") == "repository") (venue, issns) = ("", null);
        }
        string first = "", last = "", volume = "", issue = "";
        if (w.TryGetProperty("biblio", out var b) && b.ValueKind == JsonValueKind.Object)
            (first, last, volume, issue) = (Str(b, "first_page"), Str(b, "last_page"), Str(b, "volume"), Str(b, "issue"));
        return new ReferenceAnswer
        {
            Service = OpenAlex,
            Title = Str(w, "title") is { Length: > 0 } t ? t : Str(w, "display_name"),
            Doi = Null(Regex.Replace(Str(w, "doi"), @"^https?://(dx\.)?doi\.org/", "", RegexOptions.IgnoreCase)),
            Authors = authors,
            Venue = venue,
            Details = new ReferenceDetails
            {
                Volume = Null(volume),
                Issue = Null(issue),
                Pages = first.Length == 0 ? null : last.Length == 0 || last == first ? first : $"{first}–{last}",
                Publisher = Str(w, "type") == "proceedings-article" || venue.Contains("Proceedings", StringComparison.OrdinalIgnoreCase) ? Null(host) : null,
                Issns = issns,
            },
        };
    }

    public static ReferenceAnswer? FromArxiv(string xml)
    {
        XNamespace atom = "http://www.w3.org/2005/Atom";
        var entry = XDocument.Parse(xml).Root?.Element(atom + "entry");
        string id = entry?.Element(atom + "id")?.Value ?? "";
        if (entry == null || ReferenceDetails.ArxivIdOf(id) is not { } arxivId) return null;
        return new ReferenceAnswer
        {
            Service = Arxiv,
            Title = Regex.Replace(entry.Element(atom + "title")?.Value ?? "", @"\s+", " ").Trim(),
            Authors = entry.Elements(atom + "author").Select(a => (a.Element(atom + "name")?.Value ?? "").Trim()).Where(n => n.Length > 0).ToList(),
            Details = new ReferenceDetails { ArxivId = arxivId },
        };
    }

    public static bool SameTitle(string? a, string? b)
    {
        string x = Words(a), y = Words(b);
        if (x.Length == 0 || y.Length == 0) return false;
        return x == y || x.Replace(" ", "") == y.Replace(" ", "")
            || (Math.Min(x.Length, y.Length) >= 20 && (x.StartsWith(y, StringComparison.Ordinal) || y.StartsWith(x, StringComparison.Ordinal)));
    }

    private static string Words(string? s) => Regex.Replace(Regex.Replace((s ?? "").ToLowerInvariant(), "<[^>]+>", " "), @"[^\p{L}\p{N}]+", " ").Trim();

    private static string? Null(string s) => s.Length == 0 ? null : s;

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()!.Trim(),
            JsonValueKind.Number => v.GetRawText(),
            _ => "",
        } : "";

    private static string Last(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0 && v[v.GetArrayLength() - 1].ValueKind == JsonValueKind.String
            ? Regex.Replace(v[v.GetArrayLength() - 1].GetString()!, @"\s+", " ").Trim()
            : "";

    private static List<string>? Names(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array) return null;
        var names = new List<string>();
        foreach (var a in list.EnumerateArray())
        {
            string family = Str(a, "family"), given = Str(a, "given");
            if (family.Length > 0) names.Add(given.Length > 0 ? $"{family}, {given}" : family);
        }
        return names.Count > 0 ? names : null;
    }

    private static IEnumerable<string> Strings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
            : Enumerable.Empty<string>();

    private static string First(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0 && v[0].ValueKind == JsonValueKind.String
            ? Regex.Replace(v[0].GetString()!, @"\s+", " ").Trim()
            : "";
}
