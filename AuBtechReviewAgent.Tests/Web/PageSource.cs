using System.Text.RegularExpressions;
using AuBtechReviewAgent;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A page split into a shell, child components and partial code files, read back as one text for tests that read
/// source. Each &lt;{Page}X Page="this" /&gt; tag is replaced by that component's markup, the page's code files
/// ({Page}.razor.cs and {Page}.*.cs) are appended, and "Page." and "{Page}." are taken out, so a test sees the
/// markup and code as if they were still one file. A heading the page takes from ReportHeadings (@ReportHeadings.X)
/// is put back as its text, so a test reads the heading the page shows (#1420); so is a column head the page takes
/// from a list (@ReportHeadings.IncludedColumns[1], #1449).
/// </summary>
internal static class PageSource
{
    public static string? Read(string page)
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        if (root == null) return null; // not run from the repository (packaged tests)

        string pages = Path.Join(root, "AuBtechReviewAgent", "Components", "Pages");
        string text = File.ReadAllText(Path.Join(pages, page + ".razor"));
        text = Regex.Replace(text, "<(" + page + @"[A-Z]\w*) Page=""this"" />", m => File.ReadAllText(Path.Join(pages, m.Groups[1].Value + ".razor")));
        var code = Directory.GetFiles(pages, page + ".*.cs").OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText);
        text = string.Join("\n", code.Prepend(text));
        return WithHeadings(text.Replace("Page.", "").Replace(page + ".", ""));
    }

    public static string WithHeadings(string source) => Regex.Replace(source, @"@ReportHeadings\.(\w+)(?:\[(\d)\])?", m =>
    {
        object value = typeof(ReportHeadings).GetField(m.Groups[1].Value)!.GetValue(null)!;
        return m.Groups[2].Success ? ((IReadOnlyList<string>)value)[int.Parse(m.Groups[2].Value)] : (string)value;
    });
}
