using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using FsCheck;
using FsCheck.Fluent;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// One mutation of a source answer (issue #816): what to do, where, and with which hostile value. The numbers are taken
/// modulo the size of what they pick from, so any numbers make a valid mutation and shrinking can lower them freely.
/// </summary>
public sealed record ResponseMutation(string Kind, int At, int Value);

/// <summary>A stored answer of one source and the mutations applied to it. With none, it is the stored answer itself.</summary>
public sealed record ResponseCase(string Format, int Seed, IReadOnlyList<ResponseMutation> Mutations)
{
    public bool IsXml => Format == "arxiv";

    /// <summary>The answer the source would be given.</summary>
    public string Body => FsFuzz.Expand(Raw, IsXml);

    /// <summary>The mutated answer, with the placeholders of the big, deep and broken pieces not yet written out.</summary>
    public string Raw => IsXml ? FsFuzz.MutateXml(FsFuzz.SeedResponses[Format][Seed], Mutations) : FsFuzz.MutateJson(FsFuzz.SeedResponses[Format][Seed], Mutations);

    public override string ToString() =>
        $"{Format} seed {Seed}, mutations {string.Join(", ", Mutations.Select(m => $"{m.Kind}({m.At}, {m.Value})"))}: {(Raw.Length <= 2500 ? Fuzz.Escape(Raw) : "answer too long to show, replay it")}";
}

public static partial class FsFuzz
{
    public const string Surrogate = "@@SURROGATE@@", Escaped = "@@ESCAPED@@", Deep = "@@DEEP@@", Big = "@@BIG@@", Angles = "@@ANGLES@@", Control = "@@CONTROL@@";

    // Addresses a source could give: not web addresses, and web addresses written oddly.
    private static readonly string[] Links =
    {
        "javascript:alert(1)", "JaVaScRiPt:alert(1)", "data:text/html,<script>alert(1)</script>", "file:///etc/passwd", "//evil.example/x",
        " http://x.example/", "http:/x.example", "HTTP://X.EXAMPLE/A", "https:", "ftp://x.example/", "mailto:a@b.example", "vbscript:x",
        "http://", "https://exa mple.example/", "\thttps://x.example/", "http://x.example/\u0000", "", "   ", "x", "https://x.example/" + Surrogate,
    };

    // JSON text of values that do not belong where they are put: wrong types, missing values, huge and negative numbers.
    private static readonly string[] Values =
    {
        "null", "true", "false", "0", "-1", "-2147483649", "2147483647", "2147483648", "9223372036854775808", "1e999", "-1e999", "1.5", "0.1e1",
        "[]", "{}", "[null]", "[[]]", "[{}]", "{\"a\":{\"b\":[1,2,{}]}}", "\"\"", "\"\\u0000\"", "\"<script>alert(1)</script>\"",
        "\"" + Surrogate + "\"", "\"" + Escaped + "\"", "\"" + Big + "\"", "\"" + Angles + "\"", "\"" + Deep + "\"", "\"2147483648\"", "\"10.1/\\n\\r\\t x\"", "\"\u202E\u200B\uFEFF\"",
    };

    private static readonly string[] Words =
    {
        "<script>alert(1)</script>", "&amp;&lt;&gt;", "&#xD800;", "&#0;", "&#x110000;", "&undefined;", Control, "\u202E", "javascript:alert(1)",
        "<![CDATA[x]]>", "]]>", "<!--", "-->", "<?pi x?>", Surrogate, Big, Angles, "10.1234/a b", "2407.00334v2", "../../etc/passwd", "",
    };

    private static readonly string[] JsonKinds = { "set", "set", "link", "link", "remove", "extra", "duplicate", "truncate", "bom", "wrap" };
    private static readonly string[] XmlKinds = { "text", "text", "link", "remove", "extra", "duplicate", "cdata", "attribute", "truncate", "entities", "external", "doctype", "wrap" };

    /// <summary>Stored answers of one source (<paramref name="format"/>) with up to six mutations.</summary>
    public static Arbitrary<ResponseCase> Responses(string format)
    {
        var kinds = format == "arxiv" ? XmlKinds : JsonKinds;
        var mutation = Gen.Elements(kinds).SelectMany(k => Gen.Choose(0, 10_000).SelectMany(at => Gen.Choose(0, 10_000).Select(v => new ResponseMutation(k, at, v))));
        var gen = Gen.Choose(0, SeedResponses[format].Length - 1).SelectMany(seed => Gen.Sized(size => Gen.Choose(0, Math.Min(size, 6)))
            .SelectMany(n => Gen.ArrayOf(mutation, n)).Select(ms => new ResponseCase(format, seed, ms)));
        return Arb.From(gen, ShrinkCase);
    }

    /// <summary>Nearer to the stored answer: no mutations, one mutation less, then smaller numbers in each.</summary>
    public static IEnumerable<ResponseCase> ShrinkCase(ResponseCase c)
    {
        if (c.Mutations.Count == 0) yield break;
        yield return c with { Mutations = Array.Empty<ResponseMutation>() };
        for (int i = 0; i < c.Mutations.Count; i++) yield return c with { Mutations = c.Mutations.Where((_, j) => j != i).ToArray() };
        for (int i = 0; i < c.Mutations.Count; i++)
        {
            var m = c.Mutations[i];
            if (m.Value > 0) yield return c with { Mutations = c.Mutations.Select((x, j) => j == i ? m with { Value = m.Value / 2 } : x).ToArray() };
            if (m.At > 0) yield return c with { Mutations = c.Mutations.Select((x, j) => j == i ? m with { At = m.At / 2 } : x).ToArray() };
        }
    }

    /// <summary>Writes out the placeholders: a lone surrogate (raw in XML, as an escape in JSON, as a JSON text is never invalid UTF-16), nesting deeper than a reader allows, a long text, and many "&lt;".</summary>
    public static string Expand(string raw, bool xml) => raw
        .Replace("\"" + Deep + "\"", string.Concat(Enumerable.Repeat("[", 100)) + string.Concat(Enumerable.Repeat("]", 100)))
        .Replace(Surrogate, xml ? "\uD800x" : "\\uD800x")
        .Replace(Escaped, "\\uD800x")
        .Replace(Big, new string('a', 200_000))
        .Replace(Angles, new string('<', 20_000))
        .Replace(Control, "\u0001");

    internal static string MutateJson(string seed, IReadOnlyList<ResponseMutation> mutations)
    {
        JsonNode? root = JsonNode.Parse(seed);
        foreach (var m in mutations.Where(m => m.Kind is "set" or "link" or "remove" or "extra" or "duplicate"))
        {
            var nodes = Walk(root).ToList();
            if (nodes.Count == 0) continue;
            var links = nodes.Where(n => n.Key is string k && (k.Contains("url", StringComparison.OrdinalIgnoreCase) || k.Contains("link", StringComparison.OrdinalIgnoreCase))).ToList();
            var (parent, key, node) = m.Kind == "link" && links.Count > 0 ? links[m.At % links.Count] : nodes[m.At % nodes.Count];
            string value = m.Kind == "link" ? "\"" + Links[m.Value % Links.Length] + "\"" : Values[m.Value % Values.Length];
            if (value.Contains(Surrogate) || value.Contains('\u0000')) value = value.Replace("\u0000", "\\u0000");
            switch (m.Kind)
            {
                case "set" or "link": Put(ref root, parent, key, JsonNode.Parse(value)); break;
                case "remove": Put(ref root, parent, key, null, remove: true); break;
                case "extra" when node is JsonObject o: o["extra" + m.At] = JsonNode.Parse(value); break;
                case "duplicate" when parent is JsonArray a && key is int i: a.Insert(i, node?.DeepClone()); break;
            }
        }
        string text = root?.ToJsonString() ?? "null";
        foreach (var m in mutations.Where(m => m.Kind is "truncate" or "bom" or "wrap"))
            text = m.Kind switch
            {
                "truncate" => text[..(text.Length == 0 ? 0 : m.At % text.Length)],
                "bom" => "\uFEFF" + text,
                _ => "[" + text + "]",
            };
        return text;
    }

    private static IEnumerable<(JsonNode? Parent, object? Key, JsonNode? Node)> Walk(JsonNode? root)
    {
        var stack = new Stack<(JsonNode? Parent, object? Key, JsonNode? Node)>();
        stack.Push((null, null, root));
        while (stack.Count > 0)
        {
            var item = stack.Pop();
            yield return item;
            if (item.Node is JsonObject o) foreach (var p in o.ToList()) stack.Push((o, p.Key, p.Value));
            else if (item.Node is JsonArray a) for (int i = a.Count - 1; i >= 0; i--) stack.Push((a, i, a[i]));
        }
    }

    private static void Put(ref JsonNode? root, JsonNode? parent, object? key, JsonNode? value, bool remove = false)
    {
        switch (parent)
        {
            case null: root = remove ? null : value; break;
            case JsonObject o when key is string k: if (remove) o.Remove(k); else o[k] = value; break;
            case JsonArray a when key is int i: if (remove) a.RemoveAt(i); else a[i] = value; break;
        }
    }

    internal static string MutateXml(string seed, IReadOnlyList<ResponseMutation> mutations)
    {
        var doc = XDocument.Parse(seed);
        foreach (var m in mutations.Where(m => m.Kind is "text" or "link" or "remove" or "extra" or "duplicate" or "cdata" or "attribute"))
        {
            var all = doc.Descendants().ToList();
            var targets = m.Kind == "link" ? all.Where(e => e.Name.LocalName is "id" or "doi").ToList() : all;
            if (targets.Count == 0) continue;
            var e = targets[m.At % targets.Count];
            string word = new string((m.Kind == "link" ? Links[m.Value % Links.Length] : Words[m.Value % Words.Length]).Where(c => c >= ' ' || c == '\n').ToArray());
            switch (m.Kind)
            {
                case "text" or "link": if (!e.HasElements) e.Value = word; break;
                case "cdata": if (!e.HasElements) e.ReplaceNodes(new XCData(word.Replace("]]>", "]]"))); break;
                case "remove": if (e != doc.Root) e.Remove(); break;
                case "extra": e.Add(new XElement(e.Name.Namespace + "extra", word)); break;
                case "duplicate": if (e != doc.Root) e.AddAfterSelf(new XElement(e)); break;
                case "attribute": e.SetAttributeValue("a" + m.At, word); break;
            }
        }
        string text = doc.ToString(SaveOptions.DisableFormatting);
        foreach (var m in mutations.Where(m => m.Kind is "truncate" or "entities" or "external" or "doctype" or "wrap"))
            text = m.Kind switch
            {
                "truncate" => text[..(text.Length == 0 ? 0 : m.At % text.Length)],
                "entities" => Doctype("<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\"><!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">", "&c;", text),
                "external" => Doctype("<!ENTITY x SYSTEM \"file:///etc/passwd\">", "&x;", text),
                "doctype" => Doctype("<!ENTITY % p SYSTEM \"http://127.0.0.1:9/x.dtd\"> %p;", "", text),
                _ => "<wrap>" + text + "</wrap>",
            };
        return text;
    }

    // The declaration goes before the root and the entity goes into the first title, or after the first "<id>" when there is none.
    private static string Doctype(string declarations, string use, string text)
    {
        string withUse = text.Contains("<title>") ? text.Replace("<title>", "<title>" + use) : text;
        int root = withUse.IndexOf("<feed", StringComparison.Ordinal);
        return root < 0 ? withUse : withUse.Insert(root, "<!DOCTYPE feed [" + declarations + "]>");
    }
}
