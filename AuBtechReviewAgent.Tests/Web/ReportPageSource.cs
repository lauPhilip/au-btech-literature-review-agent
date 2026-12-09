namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The report page's source as one text, for tests that read it: SpecMatrix.razor with each section component
/// (&lt;SpecMatrixX Page="this" /&gt;) put back where its tag stands, followed by the page's code-behind files. The sections
/// read the page's state through "Page." (and its static helpers through "SpecMatrix."), which is taken out, so a test
/// sees the markup as the page renders it. The output page every review shares (Components/Paper/ReportShell.razor,
/// issue #1421) lays the page out, so its source is put in front.
/// </summary>
internal static class ReportPageSource
{
    public static string? Read() => PageSource.Read("SpecMatrix") is { } page ? Shell() + "\n" + page : null;

    public static string Shell()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return root == null ? "" : File.ReadAllText(Path.Join(root, "AuBtechReviewAgent", "Components", "Paper", "ReportShell.razor"));
    }
}
