using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The docs name the code as it is (issue #257): every file or folder that a Markdown page names in backticks exists
/// in the repository. Names of files a run writes (run.json, main.tex) are not repository files, so a bare name is
/// only checked when it has a code extension, and a path only when its first folder is one of the repository's.
/// A partial class may be named by its last part: `ReportCitations.cs` for `PrismaReviewEngine.ReportCitations.cs`.
/// The changelog is history and is left out, as are the vendored libraries' own READMEs.
/// Every relative link in a tracked Markdown file (the changelog included) resolves to a tracked file or folder, and
/// every #anchor into a Markdown file to one of its headings by GitHub's rules: lower case, punctuation dropped, each
/// space a hyphen, a repeated heading -1, -2. A link inside code is not a link. A leading / is the repository root.
/// </summary>
public class DocPathsTests
{
    private static readonly string[] CodeExtensions =
        { ".cs", ".razor", ".js", ".mjs", ".css", ".py", ".yml", ".csproj", ".svg", ".png", ".gif", ".htm", ".ps1", ".sh" };

    // Names the docs use on purpose for a file that does not exist: the example in "Adding a database".
    private static readonly string[] Placeholders = { "XyzSource.cs" };

    private static readonly Regex InlineLink = new(@"\]\(\s*<?([^)\s>]+)>?(?:\s+""[^""]*"")?\s*\)");
    private static readonly Regex ReferenceLink = new(@"^\s{0,3}\[[^\]]+\]:\s*<?([^\s>]+)>?");
    private static readonly Regex Heading = new(@"^ {0,3}#{1,6}\s+(.*?)(\s+#+)?\s*$");
    private static readonly Regex HtmlAnchor = new(@"<a\s+(?:name|id)=""([^""]+)""");

    private static List<string>? TrackedFiles(out string root)
    {
        root = AppContext.BaseDirectory;
        string? dir = root;
        while (dir != null && !File.Exists(Path.Join(dir, "AuBtechReviewAgent.sln"))) dir = Path.GetDirectoryName(dir);
        if (dir == null) return null;
        root = dir;
        var git = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }.WithoutGitVariables();
        foreach (string arg in new[] { "-C", dir, "ls-files", "-z" }) git.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(git)!;
            string listing = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 ? listing.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList() : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null; // git is not installed
        }
    }

    [Fact]
    public void EveryFileTheDocsNameExists()
    {
        var files = TrackedFiles(out string root);
        if (files == null) return; // not run from a git checkout (packaged tests)

        var names = files.Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
        var dirs = files.SelectMany(f =>
        {
            var parts = f.Split('/');
            return Enumerable.Range(1, parts.Length - 1).Select(i => string.Join('/', parts.Take(i)));
        }).ToHashSet(StringComparer.Ordinal);
        var dirNames = dirs.Select(d => d[(d.LastIndexOf('/') + 1)..]).ToHashSet(StringComparer.Ordinal);

        bool Exists(string name)
        {
            name = name.TrimEnd('/');
            if (files.Contains(name) || dirs.Contains(name)) return true;
            if (files.Any(f => f.EndsWith("/" + name, StringComparison.Ordinal)) || dirs.Any(d => d.EndsWith("/" + name, StringComparison.Ordinal))) return true;
            string extension = Path.GetExtension(name);
            if (extension.Length == 0)
                return name.Contains('/')
                    ? files.Any(f => CodeExtensions.Any(e => f == name + e || f.EndsWith("/" + name + e, StringComparison.Ordinal)))
                    : dirNames.Contains(name);
            string file = Path.GetFileName(name);
            return names.Contains(file) || names.Any(n => n!.EndsWith("." + file, StringComparison.Ordinal));
        }

        var stale = new List<string>();
        foreach (string doc in files.Where(f => f.EndsWith(".md", StringComparison.Ordinal) && f != "CHANGELOG.md" && !f.Contains("/wwwroot/lib/")))
        {
            var lines = File.ReadAllLines(Path.Join(root, doc));
            for (int i = 0; i < lines.Length; i++)
                foreach (Match m in Regex.Matches(lines[i], @"`([^`\s]+)`"))
                {
                    string name = m.Groups[1].Value.TrimEnd('.', ',', ';', ':');
                    if (name.StartsWith("http", StringComparison.Ordinal) || "/.$-~".Contains(name[0]) || Regex.IsMatch(name, @"[*<>{}()=?&]")) continue;
                    if (Placeholders.Contains(name)) continue;
                    if (name.Contains('/'))
                    {
                        string first = name.Split('/')[0];
                        if (!dirNames.Contains(first) && !names.Contains(first)) continue; // a path in a run folder, not the repository
                    }
                    else if (!CodeExtensions.Contains(Path.GetExtension(name))) continue; // a file a run writes, such as run.json
                    if (!Exists(name)) stale.Add($"{doc}:{i + 1} names `{name}`");
                }
        }

        Assert.True(stale.Count == 0, "These files are named in the docs but are not in the repository:\n" + string.Join("\n", stale));
    }

    public static string GitHubAnchor(string heading)
    {
        string text = Regex.Replace(heading, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
        text = Regex.Replace(text, "<[^>]+>", "").Replace("`", "").Replace("*", "").Trim().ToLowerInvariant();
        return new string(text.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_').Select(c => c == ' ' ? '-' : c).ToArray());
    }

    private static IEnumerable<(int Line, string Text)> Prose(string[] lines)
    {
        string? fence = null;
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                if (fence == null) fence = trimmed[..3];
                else if (trimmed.StartsWith(fence, StringComparison.Ordinal)) fence = null;
                continue;
            }
            if (fence == null) yield return (i + 1, lines[i]);
        }
    }

    private static HashSet<string> Anchors(string[] lines)
    {
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, text) in Prose(lines))
        {
            var heading = Heading.Match(text);
            if (heading.Success)
            {
                string slug = GitHubAnchor(heading.Groups[1].Value);
                int count = seen.GetValueOrDefault(slug);
                seen[slug] = count + 1;
                anchors.Add(count == 0 ? slug : $"{slug}-{count}");
            }
            foreach (Match html in HtmlAnchor.Matches(text)) anchors.Add(html.Groups[1].Value);
        }
        return anchors;
    }

    public static List<string> BrokenLinks(string doc, string[] lines, IReadOnlySet<string> files, Func<string, string[]> read)
    {
        var dirs = files.SelectMany(f => f.Split('/').SkipLast(1).Select((_, i) => string.Join('/', f.Split('/').Take(i + 1)))).ToHashSet(StringComparer.Ordinal);
        var broken = new List<string>();
        foreach (var (line, text) in Prose(lines))
        {
            string plain = Regex.Replace(text, "`[^`]*`", "");
            var targets = InlineLink.Matches(plain).Select(m => m.Groups[1].Value).Concat(ReferenceLink.Matches(plain).Select(m => m.Groups[1].Value));
            foreach (string link in targets)
            {
                if (Regex.IsMatch(link, @"^[A-Za-z][A-Za-z0-9+.-]*:")) continue;
                int hash = link.IndexOf('#');
                string path = Uri.UnescapeDataString(hash < 0 ? link : link[..hash]);
                string anchor = hash < 0 ? "" : link[(hash + 1)..];
                string target = path.Length == 0 ? doc : Resolve(path.StartsWith('/') ? path.TrimStart('/') : Path.Join(Path.GetDirectoryName(doc), path));
                if (target.Length > 0 && !files.Contains(target) && !dirs.Contains(target))
                    broken.Add($"{doc}:{line} links to {link}, which is not in the repository");
                else if (anchor.Length > 0 && target.EndsWith(".md", StringComparison.Ordinal) && !Anchors(read(target)).Contains(anchor))
                    broken.Add($"{doc}:{line} links to {link}, but {target} has no heading #{anchor}");
            }
        }
        return broken;
    }

    private static string Resolve(string path)
    {
        var parts = new List<string>();
        foreach (string part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); else parts.Add(part); }
            else if (part != ".") parts.Add(part);
        }
        return string.Join('/', parts);
    }

    [Theory]
    [InlineData("Machine-readable surfaces: robots.txt, llms.txt and the DOI", "machine-readable-surfaces-robotstxt-llmstxt-and-the-doi")]
    [InlineData("The `run.json` file", "the-runjson-file")]
    [InlineData("**What** the checks do and do not catch", "what-the-checks-do-and-do-not-catch")]
    [InlineData("A & B", "a--b")]
    [InlineData("snake_case and Ünïcode", "snake_case-and-ünïcode")]
    [InlineData("See [page 7](07-extending.md)", "see-page-7")]
    public void AnchorsFollowGitHubsRules(string heading, string anchor) => Assert.Equal(anchor, GitHubAnchor(heading));

    [Theory]
    [InlineData("[ok](b.md) [ok](../README.md) [ok](/docs/b.md#two) [ok](b.md#two-1) [ok](#one) [web](https://x.org/a.md#no)", "")]
    [InlineData("[ok](b.md \"title\") [dir](../docs) [ok](%62.md) `[code](missing.md)`", "")]
    [InlineData("[gone](missing.md)", "missing.md")]
    [InlineData("[gone](/path)", "/path")]
    [InlineData("[no heading](b.md#three)", "b.md#three")]
    [InlineData("[no heading](#nowhere)", "#nowhere")]
    [InlineData("[ref]: ../missing/c.md", "../missing/c.md")]
    public void LinksMustResolveToAFileAndAHeading(string markdown, string broken)
    {
        var files = new HashSet<string>(StringComparer.Ordinal) { "README.md", "docs/a.md", "docs/b.md" };
        string[] b = { "# Two", "```", "# Three", "```", "## Two" };
        string[] a = { "# One", markdown, "```", "[fenced](missing.md)", "```" };
        var found = BrokenLinks("docs/a.md", a, files, path => path == "docs/b.md" ? b : a);
        Assert.Equal(broken.Length == 0 ? Array.Empty<string>() : new[] { broken }, found.Select(f => Regex.Match(f, "links to (\\S+),").Groups[1].Value));
    }

    [Fact]
    public void EveryMarkdownLinkResolves()
    {
        var files = TrackedFiles(out string root);
        if (files == null) return;
        var set = files.ToHashSet(StringComparer.Ordinal);
        string[] Read(string path) => File.ReadAllLines(Path.Join(root, path));
        var broken = files.Where(f => f.EndsWith(".md", StringComparison.Ordinal) && !f.Contains("/wwwroot/lib/"))
            .SelectMany(doc => BrokenLinks(doc, Read(doc), set, Read)).ToList();
        Assert.True(broken.Count == 0, "These Markdown links do not resolve:\n" + string.Join("\n", broken));
    }
}
