using System.Text.RegularExpressions;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// AU Passata (issue #540): Aarhus University's typeface belongs to AU and may be handed out only from a site AU controls,
/// so the site names it first in its font stacks but asks only for a copy installed on the visitor's computer. These tests
/// guard that no Passata font file enters the repository, that its faces use local() alone, and that no style sheet loads
/// a font from another site, so the Content-Security-Policy can keep font-src 'self'.
/// </summary>
public class AuPassataFontTests
{
    private static readonly string[] FontExtensions = { ".ttf", ".otf", ".woff", ".woff2", ".eot", ".pfb", ".afm", ".tfm", ".vf" };
    private static readonly string[] SkippedFolders = { ".git", "node_modules", "bin", "obj", "TestResults" };

    private static string? Root()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return root;
    }

    private static string Read(string root, params string[] path) => File.ReadAllText(Path.Join(new[] { root, "AuBtechReviewAgent" }.Concat(path).ToArray()));

    private static IEnumerable<string> Files(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder)) yield return file;
        foreach (var sub in Directory.EnumerateDirectories(folder))
            if (!SkippedFolders.Contains(Path.GetFileName(sub)))
                foreach (var file in Files(sub)) yield return file;
    }

    [Fact]
    public void NoPassataFontFileIsInTheRepository()
    {
        if (Root() is not { } root) return; // packaged tests
        var passata = Files(root)
            .Where(f => FontExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Where(f => Path.GetFileName(f).Contains("passata", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Empty(passata);
    }

    [Fact]
    public void PassataFacesAskOnlyForAnInstalledCopy()
    {
        if (Root() is not { } root) return;
        var faces = Regex.Matches(Read(root, "wwwroot", "app.css"), @"@font-face\s*\{[^}]*\}").Select(m => m.Value)
            .Where(f => f.Contains("Passata", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, faces.Count); // regular and bold
        foreach (var face in faces)
        {
            Assert.Contains("font-family: 'AU Passata Local'", face);
            Assert.Contains("local('", face);
            Assert.DoesNotContain("url(", face);
        }
    }

    [Fact]
    public void NoStyleSheetLoadsAFontFromAnotherSite()
    {
        if (Root() is not { } root) return;
        var app = Path.Join(root, "AuBtechReviewAgent");
        var sheets = Files(Path.Join(app, "wwwroot")).Concat(Files(Path.Join(app, "Styles")))
            .Where(f => f.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains(Path.Join("wwwroot", "lib"), StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(sheets);
        var remote = new Regex(@"url\(\s*['""]?\s*(?:https?:)?//|@import\s+(?:url\()?\s*['""]?\s*(?:https?:)?//", RegexOptions.IgnoreCase);
        foreach (var sheet in sheets)
            foreach (Match face in Regex.Matches(File.ReadAllText(sheet), @"@font-face\s*\{[^}]*\}|@import[^;]*;"))
                Assert.False(remote.IsMatch(face.Value), $"{Path.GetFileName(sheet)} loads a font from another site: {face.Value}");
        Assert.Contains("font-src 'self'", SecurityHeaders.ContentSecurityPolicy(isDevelopment: false));
    }

    [Fact]
    public void TheFontStacksNamePassataFirstAndKeepInterAndPoppins()
    {
        if (Root() is not { } root) return;
        string config = Read(root, "tailwind.config.js");
        Assert.Contains("sans: ['\"AU Passata Local\"', '\"AU Passata\"', 'Inter',", config);
        Assert.Contains("display: ['\"AU Passata Local\"', '\"AU Passata\"', 'Poppins',", config);

        string built = Read(root, "wwwroot", "css", "tailwind.css");
        Assert.Contains("font-family:AU Passata Local,AU Passata,Inter,", built);
        Assert.Contains("font-family:AU Passata Local,AU Passata,Poppins,", built);
        Assert.Contains("url(../fonts/inter-latin-wght-normal.woff2)", built); // the self-hosted fallback is still served

        string paper = Read(root, "wwwroot", "css", "report-paper.css");
        Assert.Contains(".af-wordmark { font-family: \"AU Passata Local\", \"AU Passata\", Poppins,", paper);
        Assert.Contains(".journal { font-family: var(--paper-serif); }", paper); // the printed report keeps its serif body
    }
}
