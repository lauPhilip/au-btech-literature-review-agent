using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// tools/test-scope.sh (issue #394) picks the tests a change can affect. These tests feed it lists of changed paths
/// and check what it picks against the test folders as they are, read here independently of the script. They run
/// where bash and git are found (CI, Linux, macOS) and pass quietly elsewhere.
/// </summary>
public class TestScopeTests
{
    private static string? Root()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Join(root, "AuBtechReviewAgent.sln"))) root = Path.GetDirectoryName(root);
        if (root == null) return null;
        string git = Path.Join(root, ".git");
        return Directory.Exists(git) || File.Exists(git) ? root : null; // a worktree's .git is a file
    }

    /// <summary>The script's answer for these changed paths, or null when it cannot run here.</summary>
    private static string? Scope(params string[] paths) => ScopeWith(Array.Empty<string>(), paths);

    private static string? ScopeWith(string[] options, string[] paths)
    {
        string? root = Root();
        if (root == null || OperatingSystem.IsWindows()) return null;
        var bash = new ProcessStartInfo("bash")
        {
            WorkingDirectory = root, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false,
        }.WithoutGitVariables();
        foreach (string arg in new[] { "tools/test-scope.sh", "--paths" }.Concat(options)) bash.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(bash)!;
            process.StandardInput.Write(string.Join('\n', paths) + "\n");
            process.StandardInput.Close();
            var error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, "test-scope.sh failed: " + error.Result);
            return output;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null; // bash is not installed
        }
    }

    private static HashSet<string> Classes(string filter) =>
        Regex.Matches(filter, @"FullyQualifiedName~\.(\w+)\.").Select(m => m.Groups[1].Value).ToHashSet();

    /// <summary>The test classes declared in a test folder's files that hold tests.</summary>
    private static HashSet<string> TestClassesIn(string folder) =>
        Directory.GetFiles(Path.Join(Root()!, "AuBtechReviewAgent.Tests", folder), "*.cs", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .Where(text => text.Contains("[Fact") || text.Contains("[Theory"))
            .SelectMany(text => Regex.Matches(text, @"^public (?:sealed )?(?:partial )?class (\w+)", RegexOptions.Multiline))
            .Select(m => m.Groups[1].Value)
            .ToHashSet();

    private static readonly string[] Always = { "ModuleKitTests", "FileLengthTests", "CommentRuleTests", "InjectionAttackSetTests" };

    private static readonly string[] DocTests = { "DocPathsTests", "FileLengthTests", "WikiDocsTests", "WikiPagesTests", "LlmsTxtTests", "MetricsExportTests" };

    [Fact]
    public void DocsAloneRunTheDocTestsAndNothingElse()
    {
        string[] docs = { "docs/wiki/07-extending-and-testing.md", "README.md", "AuBtechReviewAgent/Search/README.md", "LICENSE" };
        string? scope = Scope(docs);
        string? kind = ScopeWith(new[] { "--kind" }, docs);
        string? none = ScopeWith(new[] { "--kind" }, Array.Empty<string>());
        if (scope == null || kind == null || none == null) return;
        Assert.Equal(DocTests.ToHashSet(), Classes(scope));
        Assert.Equal("docs", kind);
        Assert.Equal("none", none);
        Assert.Equal("NONE", Scope());
    }

    [Theory]
    [InlineData("AuBtechReviewAgent/Synthesis/Removed.cs")]
    [InlineData("AuBtechReviewAgent/Report/Removed.cs")]
    [InlineData("AuBtechReviewAgent/Program.cs")]
    [InlineData("AuBtechReviewAgent/AuBtechReviewAgent.csproj")]
    [InlineData("AuBtechReviewAgent.Tests/AuBtechReviewAgent.Tests.csproj")]
    [InlineData("AuBtechReviewAgent.Tests/Support/FakeChatService.cs")]
    [InlineData("Directory.Build.props")]
    [InlineData("somewhere/new.txt")]
    public void SharedOrUnknownFilesRunTheWholeSuite(string path)
    {
        string? scope = Scope("docs/wiki/a.md", path);
        if (scope == null) return;
        Assert.Equal("ALL", scope);
    }

    [Theory]
    [InlineData("AuBtechReviewAgent/Sources/SourceCatalog.cs", "Sources", "Web Search Verification")]
    [InlineData("AuBtechReviewAgent/Llm/LlmJson.cs", "Llm Pipeline Report", "Web Api")]
    [InlineData("AuBtechReviewAgent/Pipeline/ReviewModule.cs", "Pipeline Report", "Web Search")]
    [InlineData("AuBtechReviewAgent/Verification/Grounding.cs", "Verification Pipeline Report Synthesis", "Web Search")]
    [InlineData("AuBtechReviewAgent/Synthesis/ArtifactBuilder.cs", "Synthesis Pipeline Report", "Search Api")]
    [InlineData("AuBtechReviewAgent/Report/AiMarking.cs", "Report Pipeline", "Web Search")]
    public void ACodeFolderRunsItsTestFoldersAndTheAlwaysSetButNotTheOthers(string path, string folders, string untouched)
    {
        string? scope = Scope(path);
        if (scope == null) return;
        var picked = Classes(scope);

        Assert.All(folders.Split(' '), folder => Assert.Superset(TestClassesIn(folder), picked));
        Assert.Superset(TestClassesIn("Security"), picked);
        Assert.Superset(Always.ToHashSet(), picked);
        Assert.All(untouched.Split(' '), folder => Assert.Empty(TestClassesIn(folder).Intersect(picked)));
    }

    [Fact]
    public void ComponentsRunTheWebTests()
    {
        string? scope = Scope("AuBtechReviewAgent/Components/Pages/About.razor");
        if (scope == null) return;
        Assert.Superset(TestClassesIn("Web"), Classes(scope));
        Assert.Empty(TestClassesIn("Search").Intersect(Classes(scope)));
    }

    [Theory]
    [InlineData("AuBtechReviewAgent/Modules/Multivocal/GreySources/GreySource.cs")]
    [InlineData("AuBtechReviewAgent/Modules/Multivocal/Screening/MultivocalScreener.cs")]
    [InlineData("AuBtechReviewAgent/Modules/Multivocal/Paper/MultivocalWriter.cs")]
    [InlineData("AuBtechReviewAgent/Modules/Multivocal/MultivocalModule.cs")]
    public void AModuleRunsTheTestsThatNameItsTypes(string path)
    {
        string? scope = Scope(path);
        if (scope == null) return;
        var picked = Classes(scope);

        Assert.Superset(new HashSet<string> { "MultivocalPlanTests", "GreySourceTests", "MultivocalPagesTests" }, picked);
        Assert.NotEmpty(TestClassesIn(Path.Join("Modules", "Multivocal")));
        Assert.Superset(TestClassesIn(Path.Join("Modules", "Multivocal")), picked);
        Assert.Superset(Always.ToHashSet(), picked);
        Assert.Empty(TestClassesIn("Search").Intersect(picked));
    }

    [Theory]
    [InlineData("AuBtechReviewAgent.Tests/Web/PageSource.cs", "PageSource")]
    [InlineData("AuBtechReviewAgent.Tests/Modules/Multivocal/LongGreyRun.cs", "LongGreyRun")]
    public void ATestFileRunsItselfAndTheTestsThatUseItsClasses(string path, string type)
    {
        string? scope = Scope(path);
        if (scope == null) return;
        var picked = Classes(scope);
        var users = Directory.GetFiles(Path.Join(Root()!, "AuBtechReviewAgent.Tests"), "*Tests.cs", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(File.ReadAllText(f), $@"\b{type}\b"))
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .ToList();

        Assert.NotEmpty(users);
        Assert.All(users, user => Assert.Contains(user, picked));
    }

    [Fact]
    public void WorkflowsRunOnlyTheAlwaysSetAndDocsWithCodeAddTheDocTests()
    {
        string? workflow = Scope(".github/workflows/ci.yml");
        string? mixed = Scope(".github/workflows/ci.yml", "docs/wiki/a.md");
        string? kind = ScopeWith(new[] { "--kind" }, new[] { ".github/workflows/ci.yml", "docs/wiki/a.md" });
        string? script = Scope("tools/test-scope.sh");
        string? check = Scope("AuBtechReviewAgent.Tests/Support/CommentRuleTests.cs");
        if (workflow == null || mixed == null || kind == null || script == null || check == null) return;

        Assert.Contains("TestScopeTests", Classes(script));
        Assert.Superset(Always.ToHashSet(), Classes(check));

        Assert.Equal("code", kind);
        Assert.Superset(Always.ToHashSet(), Classes(workflow));
        Assert.DoesNotContain("DocPathsTests", Classes(workflow));
        Assert.Superset(DocTests.ToHashSet(), Classes(mixed));
    }

    /// <summary>Runs a program in a folder and returns its standard output; fails the test on a non-zero exit.</summary>
    private static string Run(string folder, string program, params string[] args)
    {
        var start = new ProcessStartInfo(program)
        {
            WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        }.WithoutGitVariables();
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"{program} {string.Join(' ', args)} failed: {error.Result}");
        return output;
    }

    [Fact]
    public void BaseMeasuresFromTheMergeBaseSoALongBranchKeepsItsOwnScope()
    {
        string? root = Root();
        if (root == null || OperatingSystem.IsWindows()) return;
        string repo = Path.Join(Path.GetTempPath(), "scope-base-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Join(repo, "tools"));
            Directory.CreateDirectory(Path.Join(repo, "AuBtechReviewAgent.Tests"));
            File.Copy(Path.Join(root, "tools", "test-scope.sh"), Path.Join(repo, "tools", "test-scope.sh"));
            File.WriteAllText(Path.Join(repo, "AuBtechReviewAgent.Tests", "OneTests.cs"),
                "public class OneTests { [Fact] public void A() { } }\n");
            File.WriteAllText(Path.Join(repo, "README.md"), "start\n");
            string[] git = { "-c", "user.name=t", "-c", "user.email=t@example.org", "-c", "commit.gpgsign=false" };
            void Commit(string message) { Run(repo, "git", git.Append("add").Append("-A").ToArray()); Run(repo, "git", git.Append("commit").Append("-q").Append("-m").Append(message).ToArray()); }
            string Scope(params string[] args) => Run(repo, "bash", new[] { "tools/test-scope.sh" }.Concat(args).ToArray());

            Run(repo, "git", "init", "-q", "-b", "main");
            Commit("start");
            Run(repo, "git", "checkout", "-q", "-b", "feature");
            Directory.CreateDirectory(Path.Join(repo, "AuBtechReviewAgent"));
            File.WriteAllText(Path.Join(repo, "AuBtechReviewAgent", "Program.cs"), "class Shared { }\n");
            Commit("shared code");
            string afterShared = Run(repo, "git", "rev-parse", "HEAD");
            File.WriteAllText(Path.Join(repo, "README.md"), "more\n");
            Commit("docs");
            Run(repo, "git", "checkout", "-q", "main");
            File.WriteAllText(Path.Join(repo, "notes.txt"), "master moved\n");
            Commit("master moves on");
            Run(repo, "git", "checkout", "-q", "feature");

            Assert.Equal("ALL", Scope("--base", "main"));
            Assert.Equal(Scope("main...HEAD"), Scope("--base", "main"));
            Assert.Equal(Scope("--base=main"), Scope("--base", "main"));
            Assert.Equal("NONE", Scope("--base", afterShared));
            Assert.Equal(Scope(afterShared + "...HEAD"), Scope("--base", afterShared));
        }
        finally
        {
            foreach (string file in Directory.EnumerateFiles(repo, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(repo, true);
        }
    }

    /// <summary>Everything in a folder, name and bytes, so a change anywhere shows.</summary>
    private static string Fingerprint(string folder) =>
        string.Join("\n", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(file => file + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))));

    [Fact]
    public void GitVariablesOfTheCallerNeverReachTheTestsGit()
    {
        if (Root() == null || OperatingSystem.IsWindows()) return;
        string decoy = Path.Join(Path.GetTempPath(), "scope-decoy-" + Guid.NewGuid().ToString("N"));
        string[] names = { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE" };
        var before = names.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        try
        {
            Directory.CreateDirectory(decoy);
            Run(decoy, "git", "init", "-q", "-b", "main");
            File.WriteAllText(Path.Join(decoy, "kept.txt"), "decoy\n");
            Run(decoy, "git", "-c", "user.name=t", "-c", "user.email=t@example.org", "add", "-A");
            Run(decoy, "git", "-c", "user.name=t", "-c", "user.email=t@example.org", "-c", "commit.gpgsign=false", "-c", "maintenance.auto=false", "-c", "gc.auto=0", "commit", "-q", "-m", "decoy");
            string untouched = Fingerprint(decoy);

            Environment.SetEnvironmentVariable("GIT_DIR", Path.Join(decoy, ".git"));
            Environment.SetEnvironmentVariable("GIT_WORK_TREE", decoy);
            Environment.SetEnvironmentVariable("GIT_INDEX_FILE", Path.Join(decoy, ".git", "index"));

            BaseMeasuresFromTheMergeBaseSoALongBranchKeepsItsOwnScope(); // starts git in its own temporary folder

            Assert.Equal(untouched, Fingerprint(decoy));
            Assert.Equal("decoy", Run(decoy, "git", "log", "-1", "--format=%s"));
            Assert.Equal("main", Run(decoy, "git", "branch", "--show-current"));
            Assert.Equal("kept.txt", Run(decoy, "git", "ls-files"));
        }
        finally
        {
            foreach (var (name, value) in before) Environment.SetEnvironmentVariable(name, value);
            if (Directory.Exists(decoy))
            {
                foreach (string file in Directory.EnumerateFiles(decoy, "*", SearchOption.AllDirectories))
                    File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(decoy, true);
            }
        }
    }
}
