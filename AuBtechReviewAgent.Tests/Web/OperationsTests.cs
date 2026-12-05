using System.Net;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// /health and the database status line. SourceStatus is shared by the whole process, so every test uses its own
/// made-up host name and looks only at that host; nothing here resets the tracker or changes its clock.
/// </summary>
public class OperationsTests
{
    private static string NewHost() => $"db-{Guid.NewGuid():N}.example";

    private static SourceStatus.HostState StateOf(string host) => SourceStatus.Snapshot().Single(h => h.Host == host);

    [Fact]
    public void AFastAnswerIsNotAProblem()
    {
        string host = NewHost();
        SourceStatus.Record(host, HttpStatusCode.OK, TimeSpan.FromSeconds(1));

        var state = StateOf(host);
        Assert.Equal(SourceStatus.Problem.None, state.LastProblem);
        Assert.NotNull(state.LastOkUtc);
        Assert.Equal(0, state.RecentProblems);
        Assert.DoesNotContain(host, SourceStatus.Summary() ?? "");
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, 1, false, false, 0, SourceStatus.Problem.RateLimited, "is rate-limiting requests")]
    [InlineData(HttpStatusCode.OK, 2, false, false, 2, SourceStatus.Problem.RateLimited, "is rate-limiting requests")]
    [InlineData(HttpStatusCode.BadGateway, 1, false, false, 0, SourceStatus.Problem.ServerError, "had server errors")]
    [InlineData(null, 30, true, false, 0, SourceStatus.Problem.Timeout, "did not answer in time")]
    [InlineData(null, 1, false, true, 0, SourceStatus.Problem.Unreachable, "could not be reached")]
    [InlineData(HttpStatusCode.OK, 18, false, false, 0, SourceStatus.Problem.Slow, "is slow (answered in 18 s)")]
    public void ProblemsAreNamedInPlainWords(HttpStatusCode? status, int seconds, bool timedOut, bool unreachable, int retries,
        SourceStatus.Problem expected, string words)
    {
        string host = NewHost();
        SourceStatus.Record(host, status, TimeSpan.FromSeconds(seconds), timedOut, unreachable, retries);

        Assert.Equal(expected, StateOf(host).LastProblem);
        Assert.Contains($"{host} {words}", SourceStatus.Summary());
    }

    [Fact]
    public void ADatabaseChipGetsItsOwnNoteOnlyWhenItHadTrouble()
    {
        string bad = NewHost(), good = NewHost();
        SourceStatus.Record(bad, HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(2));
        SourceStatus.Record(good, HttpStatusCode.OK, TimeSpan.FromMilliseconds(300));

        Assert.Equal($"{bad} is rate-limiting requests, so it is slower than usual.", SourceStatus.NoteFor(bad));
        Assert.Null(SourceStatus.NoteFor(good));
        Assert.Null(SourceStatus.NoteFor(NewHost()));
    }

    [Fact]
    public void KnownHostsGetTheirEverydayNames()
    {
        Assert.Equal("arXiv", SourceStatus.DisplayName("export.arxiv.org"));
        Assert.Equal("Semantic Scholar", SourceStatus.DisplayName("API.SemanticScholar.org"));
        Assert.Equal("other.example", SourceStatus.DisplayName("other.example"));
    }

    [Fact]
    public void ASourceWithARecentProblemMakesHealthDegraded()
    {
        string bad = NewHost(), good = NewHost();
        SourceStatus.Record(bad, HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(2));
        SourceStatus.Record(good, HttpStatusCode.OK, TimeSpan.FromMilliseconds(300));

        var checks = SiteHealth.Sources().ToList();
        var badCheck = checks.Single(c => c.Name == $"source:{bad}");
        var goodCheck = checks.Single(c => c.Name == $"source:{good}");
        Assert.Equal("degraded", badCheck.Status);
        Assert.Contains("RateLimited", badCheck.Detail);
        Assert.Contains("no successful answer yet", badCheck.Detail);
        Assert.Equal("ok", goodCheck.Status);
        Assert.Contains("last answered just now", goodCheck.Detail);
    }

    [Theory]
    [InlineData(2_000L, "ok", "MB free")]
    [InlineData(300L, "degraded", "running low")]
    [InlineData(50L, "unhealthy", "Almost no disk space")]
    public void DiskSpaceDecidesTheStorageStatus(long freeMb, string expected, string words)
    {
        string root = Path.Join(Path.GetTempPath(), $"health-{Guid.NewGuid():N}");
        try
        {
            var check = SiteHealth.Disk(root, _ => freeMb * 1024 * 1024);
            Assert.Equal(expected, check.Status);
            Assert.Contains(words, check.Detail);
            Assert.Empty(Directory.GetFiles(root)); // the probe file is cleaned up
            Assert.DoesNotContain(root, check.Detail); // no server paths in a public endpoint
        }
        finally { TestFolders.TryDelete(root); }
    }

    [Fact]
    public void UnknownFreeSpaceIsStillHealthyWhenTheFolderIsWritable()
    {
        string root = Path.Join(Path.GetTempPath(), $"health-{Guid.NewGuid():N}");
        try
        {
            var check = SiteHealth.Disk(root, _ => null);
            Assert.Equal("ok", check.Status);
            Assert.Contains("free space unknown", check.Detail);
        }
        finally { TestFolders.TryDelete(root); }
    }

    [Fact]
    public void AMissingModelKeyIsUnhealthyUnlessALocalModelIsUsed()
    {
        Assert.Equal("unhealthy", SiteHealth.Model(new LlmOptions(), keyConfigured: false).Status);
        Assert.Equal("ok", SiteHealth.Model(new LlmOptions(), keyConfigured: true).Status);
        Assert.Equal("ok", SiteHealth.Model(new LlmOptions { Provider = "OpenAICompatible", BaseUrl = "http://localhost:11434/v1" }, keyConfigured: false).Status);
    }

    [Fact]
    public void AProblemReportCarriesTheRunIdAndVersionButNothingTyped()
    {
        var runId = Guid.Parse("3f2b6c1e-8a44-4d0b-9c1a-5e7f0a1b2c3d");
        string url = SiteSeo.ProblemReportUrl(runId, "1.4.0", "Screening");
        string decoded = Uri.UnescapeDataString(url);

        Assert.StartsWith(SiteSeo.RepositoryUrl + "/issues/new?", url);
        Assert.Contains(runId.ToString(), decoded);
        Assert.Contains("1.4.0", decoded);
        Assert.Contains("Run failed during Screening (3f2b6c1e)", decoded);
        Assert.DoesNotContain(" ", url); // fully escaped
    }

    [Fact]
    public void HealthCountsTheRunsOfEveryKindAndNamesTheCommit()
    {
        var checks = new[] { new SiteHealth.Check("storage", "ok", "fine") };
        var report = SiteHealth.Create(checks, "0.3.1-alpha.0.2+40B00A0C59F6B49E121C30D1D6D98AC8F3D3C961", DateTime.UtcNow, systematicRuns: 1, multivocalRuns: 2);

        Assert.Equal(3, report.ActiveRuns); // the deploy waits for grey literature runs too, not only systematic ones
        Assert.Equal(new SiteHealth.RunCounts(1, 2), report.Runs);
        Assert.Equal("0.3.1-alpha.0.2", report.Version);
        Assert.Equal("40b00a0c59f6b49e121c30d1d6d98ac8f3d3c961", report.Commit); // the deploy compares it with the commit it built
        Assert.Equal("ok", report.Status);
        Assert.Null(SiteHealth.Create(checks, "1.0.0", DateTime.UtcNow, 0, 0).Commit);
        Assert.Equal("degraded", SiteHealth.Create(new[] { new SiteHealth.Check("model", "degraded", "slow") }, "1.0.0", DateTime.UtcNow, 0, 0).Status);
    }

    [Fact]
    public void HealthGivesTheProcessMemoryWithoutChangingTheStatus()
    {
        var memory = SiteHealth.Memory();
        Assert.True(memory.WorkingSetMb > 0);
        Assert.Contains(memory.Gc, new[] { "workstation", "server" });
        Assert.Equal(Environment.Is64BitProcess ? 64 : 32, memory.Bits);
        var report = SiteHealth.Create(new[] { new SiteHealth.Check("storage", "ok", "fine") }, "1.0.0", DateTime.UtcNow, 0, 0,
            new SiteHealth.ProcessMemory(1450, 610, 1500, "workstation", 32));

        Assert.Equal("ok", report.Status); // issue #980: a trace for a stop on the memory limit, not a health rule
        string json = System.Text.Json.JsonSerializer.Serialize(report, System.Text.Json.JsonSerializerOptions.Web);
        Assert.Contains("\"memory\":{\"workingSetMb\":1450,\"gcHeapMb\":610,\"peakWorkingSetMb\":1500,\"gc\":\"workstation\",\"bits\":32}", json);
    }
}
