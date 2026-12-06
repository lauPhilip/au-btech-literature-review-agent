using System.Reflection;
using System.Text;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.Tables;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AuBtechReviewAgent;

// The developer wiki on the site's own address, under /docs (issue #613). docs/wiki/ is the only source: its files are
// built into the app as embedded resources, so the site and GitHub's Wiki tab (wiki.yml) always show the same text.
// WikiPage is one page as the site serves it; its slug is the file name without ".md", and empty for README.md, the
// front page, which comes first and sits a little above the others in the sitemap. Sections are the page's second-level
// headings, for the side list. The page's own header shows the title, so the first-level heading leaves the body, and
// the description is the first paragraph cut at a word to at most 160 characters. Raw HTML in the Markdown is shown as
// text. A link to an anchor stays on the page and carries its path (the site's pages have <base href="/">), a link to
// another wiki page stays on the site, one to another file in the repository (relative to docs/wiki/) goes to GitHub,
// an http(s) address is kept, and any other address is dropped, keeping its words. Pictures become links, because the
// Content-Security-Policy allows no images from other sites. A code block or table that scrolls sideways takes keyboard
// focus (axe: scrollable-region-focusable).
public sealed record WikiPage(string Slug, string FileName, string Title, string Description, string Html,
    IReadOnlyList<(string Id, string Label)> Sections);

public static class WikiDocs
{
    public const string BasePath = "/docs";
    private const string ResourcePrefix = "wiki/";

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .DisableHtml()
        .Build();

    private static readonly Lazy<IReadOnlyList<WikiPage>> All = new(Load);

    public static IReadOnlyList<WikiPage> Pages => All.Value;

    public static WikiPage? Find(string? slug) =>
        Pages.FirstOrDefault(p => string.Equals(p.Slug, slug ?? "", StringComparison.OrdinalIgnoreCase));

    public static string PathOf(WikiPage page) => page.Slug.Length == 0 ? BasePath : $"{BasePath}/{page.Slug}";

    public static IEnumerable<(string Path, string ChangeFrequency, string Priority, DateTime? Changed)> SitemapPages =>
        Pages.Select(p => (PathOf(p), "monthly", p.Slug.Length == 0 ? "0.5" : "0.4", default(DateTime?)));

    public static string SourceUrl(WikiPage page) => $"{SiteSeo.RepositoryUrl}/blob/master/docs/wiki/{page.FileName}";

    private static IReadOnlyList<WikiPage> Load()
    {
        var assembly = typeof(WikiDocs).Assembly;
        var files = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Select(n => n[ResourcePrefix.Length..])
            .OrderBy(n => n.Equals("README.md", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(n => n, StringComparer.Ordinal)
            .ToList();
        return files.Select(f => Render(f, Read(assembly, ResourcePrefix + f), files)).ToList();
    }

    private static string Read(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static string SlugOf(string fileName) =>
        fileName.Equals("README.md", StringComparison.OrdinalIgnoreCase) ? "" : Path.GetFileNameWithoutExtension(fileName);

    public static WikiPage Render(string fileName, string markdown, IReadOnlyCollection<string> wikiFiles)
    {
        string slug = SlugOf(fileName);
        var doc = Markdown.Parse(markdown, Pipeline);

        var h1 = doc.Descendants<HeadingBlock>().FirstOrDefault(h => h.Level == 1);
        string title = h1 != null ? PlainText(h1.Inline) : slug;
        h1?.Parent?.Remove(h1);

        var sections = doc.Descendants<HeadingBlock>()
            .Where(h => h.Level == 2 && h.TryGetAttributes()?.Id is { Length: > 0 })
            .Select(h => (h.TryGetAttributes()!.Id!, PlainText(h.Inline)))
            .ToList();

        string description = Shorten(doc.Descendants<ParagraphBlock>().Select(p => PlainText(p.Inline)).FirstOrDefault(t => t.Length > 0) ?? title);

        foreach (var link in doc.Descendants<LinkInline>().ToList())
        {
            link.IsImage = false;
            string? url = Rewrite(link.Url, slug, wikiFiles);
            if (url == null) link.ReplaceBy(new LiteralInline(PlainText(link)), false);
            else link.Url = url;
        }
        foreach (var auto in doc.Descendants<AutolinkInline>().ToList())
        {
            if (!IsWebAddress(auto.Url)) auto.ReplaceBy(new LiteralInline(auto.Url), false);
        }
        foreach (var block in doc.Descendants<CodeBlock>()) block.GetAttributes().AddProperty("tabindex", "0");
        foreach (var table in doc.Descendants<Table>()) table.GetAttributes().AddProperty("tabindex", "0");

        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.Render(doc);
        writer.Flush();
        return new WikiPage(slug, fileName, title, description, writer.ToString(), sections);
    }

    public static string? Rewrite(string? url, string slug, IReadOnlyCollection<string> wikiFiles)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        url = url.Trim();
        string here = slug.Length == 0 ? BasePath : $"{BasePath}/{slug}";
        if (url.StartsWith('#')) return here + url;
        if (IsWebAddress(url)) return url;
        if (url.Contains(':', StringComparison.Ordinal) || url.StartsWith('/') || url.StartsWith('\\')) return null;

        int hash = url.IndexOf('#', StringComparison.Ordinal);
        string path = hash < 0 ? url : url[..hash];
        string fragment = hash < 0 ? "" : url[hash..];
        if (path.Length == 0) return here + fragment;

        string? wikiFile = wikiFiles.FirstOrDefault(f => f.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (wikiFile != null)
        {
            string target = SlugOf(wikiFile);
            return (target.Length == 0 ? BasePath : $"{BasePath}/{target}") + fragment;
        }

        var parts = new List<string> { "docs", "wiki" };
        foreach (string part in path.Split('/'))
        {
            if (part is "" or ".") continue;
            if (part == "..")
            {
                if (parts.Count == 0) return null;
                parts.RemoveAt(parts.Count - 1);
            }
            else parts.Add(Uri.EscapeDataString(Uri.UnescapeDataString(part)));
        }
        return parts.Count == 0 ? null : $"{SiteSeo.RepositoryUrl}/blob/master/{string.Join('/', parts)}{fragment}";
    }

    private static bool IsWebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static string PlainText(Inline? inline)
    {
        if (inline == null) return "";
        var sb = new StringBuilder();
        void Walk(Inline node)
        {
            switch (node)
            {
                case LiteralInline literal: sb.Append(literal.Content.AsSpan()); break;
                case CodeInline code: sb.Append(code.Content); break;
                case AutolinkInline auto: sb.Append(auto.Url); break;
                case LineBreakInline: sb.Append(' '); break;
                case ContainerInline container:
                    foreach (var child in container) Walk(child);
                    break;
            }
        }
        Walk(inline);
        return string.Join(' ', sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Shorten(string text)
    {
        const int max = 160;
        if (text.Length <= max) return text;
        int cut = text.LastIndexOf(' ', max - 1);
        return text[..(cut > 80 ? cut : max - 1)].TrimEnd(',', ';', ':', '.') + "…";
    }
}
