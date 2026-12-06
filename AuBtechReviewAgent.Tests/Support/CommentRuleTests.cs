using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// The comment rule of AGENTS.md (#1032, #1033): a code file of the app has one header comment at the top, above its
// first type, and no comments on members or lines, neither `///` nor `//`. The files git tracks under AuBtechReviewAgent/
// are read line by line. A line that starts with `///` fails anywhere; a line that starts with `//` fails once the first
// type (or, in Program.cs, the first statement) has begun. Lines inside raw string literals ("""), such as code examples
// on the API docs, are text, not comments, and are skipped. Comments at the end of a code line are not checked here.
public class CommentRuleTests
{
    private static readonly Regex TypeStart = new(@"^\s*(\[.*\]\s*)?((public|internal|private|protected|file|sealed|static|abstract|partial|readonly|ref)\s+)*(class|record|struct|interface|enum)\b", RegexOptions.Compiled);

    private static string? Root()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        return root;
    }

    private static List<string>? AppCodeFiles(string root)
    {
        var git = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }.WithoutGitVariables();
        foreach (string arg in new[] { "-C", root, "ls-files", "-z", "--", "AuBtechReviewAgent/*.cs" }) git.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(git)!;
            string listing = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) return null;
            return listing.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(f => File.Exists(Path.Join(root, f))).ToList();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    public static IReadOnlyList<int> MemberCommentLines(string[] lines, bool topLevelStatements)
    {
        var bad = new List<int>();
        bool begun = false, inRaw = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string text = lines[i].Trim();
            if (inRaw)
            {
                if (CountRawDelimiters(lines[i]) % 2 == 1) inRaw = false;
                continue;
            }
            if (text.StartsWith("///", StringComparison.Ordinal)) { bad.Add(i + 1); continue; }
            if (text.StartsWith("//", StringComparison.Ordinal)) { if (begun) bad.Add(i + 1); continue; }
            if (!begun && text.Length > 0 && (TypeStart.IsMatch(lines[i]) || IsStatement(text, topLevelStatements)))
            {
                begun = true;
            }
            if (CountRawDelimiters(lines[i]) % 2 == 1) inRaw = true;
        }
        return bad;
    }

    private static bool IsStatement(string text, bool topLevelStatements) =>
        topLevelStatements && !text.StartsWith("using ", StringComparison.Ordinal) && !text.StartsWith("namespace ", StringComparison.Ordinal) && !text.StartsWith('#');

    private static int CountRawDelimiters(string line) => Regex.Matches(line, "\"{3,}").Count;

    [Fact]
    public void AppCodeFilesHaveCommentsOnlyInTheirHeader()
    {
        string? root = Root();
        var files = root == null ? null : AppCodeFiles(root);
        if (root == null || files == null) return;

        var faults = new List<string>();
        foreach (string file in files)
        {
            var bad = MemberCommentLines(File.ReadAllLines(Path.Join(root, file)), Path.GetFileName(file) == "Program.cs");
            if (bad.Count > 0) faults.Add($"{file}: line {string.Join(", ", bad.Take(5))}");
        }
        Assert.True(faults.Count == 0, "Comments below the file header (AGENTS.md, #1032):\n" + string.Join("\n", faults));
    }

    [Fact]
    public void TheCheckTellsAHeaderFromAMemberComment()
    {
        string[] clean =
        {
            "namespace AuBtechReviewAgent;", "", "// What the file is for.", "public static class Sample", "{",
            "    public const string Example = \"\"\"", "        // shown on a page", "        \"\"\";", "}",
        };
        Assert.Empty(MemberCommentLines(clean, topLevelStatements: false));

        string[] faulty =
        {
            "namespace AuBtechReviewAgent;", "/// <summary>Old style.</summary>", "public class Sample", "{", "    // explains a line", "    int x;", "}",
        };
        Assert.Equal(new[] { 2, 5 }, MemberCommentLines(faulty, topLevelStatements: false));

        string[] program = { "// Startup.", "using System;", "var app = 1;", "// a later note" };
        Assert.Equal(new[] { 4 }, MemberCommentLines(program, topLevelStatements: true));
    }
}
