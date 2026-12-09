using System.IO.Compression;
using System.Text;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The parent of a living review update (decision 0029, step L3): a living run's archive is listed by its manifest's
/// own SHA-256 when it is written, an update accepts it only when it is unchanged and listed, and seeding unpacks it
/// and writes the chain of earlier versions. Anything else is refused with a reason before any model call. An update
/// (step L4) then screens only the records no earlier version screened and carries the earlier studies over.
/// </summary>
public class LivingParentTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "living-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private int _extractions;

    private PrismaReviewEngine Engine(params AcademicPaper[] extra) => new("test-key", "", null, null, null, new RunsOptions())
    {
        WorkspaceRoot = Path.Join(_root, "runs"),
        ChatFactory = _ => new FakeChatService().RespondsWith(prompt =>
        {
            if (prompt.Contains("You are extracting data from one study")) Interlocked.Increment(ref _extractions);
            return PipelineTests.Respond(prompt);
        }),
        SourceFactory = _ => new PipelineTests.FakeSource(extra),
        Cache = ReviewCache.Disabled,
        FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        Modules = new ReviewModulesOptions { Preview = { LivingProfile.Key } },
        LivingVersions = new LivingVersionStore(Path.Join(_root, "living")),
    };

    private async Task<(PrismaReviewEngine Engine, Guid RunId, byte[] Zip)> RunAsync(string method)
    {
        var engine = Engine();
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3,
            SelectedSources: new[] { "arxiv" }, DualScreening: false, Method: method));
        using var zip = new MemoryStream();
        Assert.True(engine.WriteWorkspaceArchive(runId, zip));
        return (engine, runId, zip.ToArray());
    }

    [Fact]
    public async Task AListedUnchangedLivingArchiveSeedsTheNextVersion()
    {
        var (engine, runId, zip) = await RunAsync(LivingProfile.Key);
        using var stream = new MemoryStream(zip);

        var parent = LivingParent.Check(stream, engine.LivingVersions);

        Assert.True(parent.Accepted, string.Join(" ", parent.Problems));
        Assert.Equal(runId, parent.RunId);
        Assert.Equal("1", parent.Version);
        Assert.Equal(LivingProfile.Key, parent.Ledger!.Method);
        Assert.True(engine.LivingVersions.Knows(runId, parent.ManifestSha256));

        string update = Path.Join(_root, "update");
        Directory.CreateDirectory(update);
        int files = await LivingParent.SeedAsync(stream, parent, update);
        Assert.True(files > 3);
        Assert.True(File.Exists(Path.Join(update, LivingParent.Folder, "transparent-process.json")));
        var chain = LivingChain.Read(update)!;
        var link = Assert.Single(chain.Versions);
        Assert.Equal((runId, "1", parent.ManifestSha256), (link.RunId, link.Version, link.ManifestSha256));
        Assert.Contains(LivingChain.FileName, new SystematicModule().ArchiveFiles);
    }

    [Fact]
    public async Task AnUpdateScreensOnlyNewRecordsAndCarriesTheEarlierStudies()
    {
        var (first, parentId, zip) = await RunAsync(LivingProfile.Key);
        var parentState = first.LoadState(parentId)!;
        int parentIncluded = parentState.Phases.Screening.Count(l => l.Decision == "Included");
        Assert.True(parentIncluded > 0);
        int firstExtractions = _extractions;

        var fresh = new AcademicPaper("SCHOLAR_new", "Agent loops checked at run time", "Run-time checks stop unsafe agent loops.", "Published: 2026",
            new() { "Ana Silva" }, "Journal of Agents", "10.1234/agents.2026.1");
        var engine = Engine(fresh);
        using var stream = new MemoryStream(zip);
        var parent = LivingParent.Check(stream, first.LivingVersions);
        var updateId = Guid.NewGuid();
        string folder = Path.Join(_root, "runs", updateId.ToString("N"));
        Directory.CreateDirectory(folder);
        await LivingParent.SeedAsync(stream, parent, folder);
        await engine.RunReviewAsync(updateId, LivingUpdate.RequestFor(parent.Ledger!) with { DualScreening = false });

        var state = engine.LoadState(updateId)!;
        var update = state.LivingUpdate!;
        Assert.Equal((parentId, "1", "2"), (update.ParentRunId, update.ParentVersion, update.Version));
        Assert.Equal(parentState.Phases.Screening.Count, update.CarriedRecords);
        Assert.Equal(parentIncluded, update.CarriedIncluded);
        Assert.Equal(parentState.Phases.Screening.Count, update.ScreenedEarlier);
        Assert.Equal(parentState.Phases.Screening.Count, state.RemovedBeforeScreening.Count(r => r.Reason == RemovedRecord.ScreenedEarlier));
        var newLog = Assert.Single(state.Phases.Screening, l => l.Origin != PrismaReviewEngine.OriginEarlierVersion);
        Assert.Equal(("SCHOLAR_new", "Included"), (newLog.PaperId, newLog.Decision));
        Assert.Equal(1, state.Stats.Included);
        Assert.Equal(parentIncluded + 1, state.Extractions.Count);
        Assert.Equal(firstExtractions / parentIncluded, _extractions - firstExtractions);
        Assert.Equal(parentState.Extractions.Select(e => e.Method.Quote), state.Extractions.Where(e => e.PaperId != "SCHOLAR_new").Select(e => e.Method.Quote));
        string protocol = File.ReadAllText(Path.Join(folder, "protocol.md"));
        Assert.Contains($"- An update of version 1 (run {parentId}), whose archive was checked", protocol);
        Assert.Contains("It becomes version 2 if it includes a new study, finds an included study retracted or changes the method, and otherwise version 1.1, a short update note", protocol);
        Assert.Contains($"The sources are asked for records from {DateTime.UtcNow.Year} on;", protocol);
        Assert.Equal(parentId, Assert.Single(LivingChain.Read(folder)!.Versions).RunId);

        string firstTex = Entry(zip, "main.tex");
        Assert.Contains(": a living systematic review (version 1)", firstTex);
        Assert.Contains("first version | next update due by", firstTex);
        Assert.Contains("This is the first version of this living review.", firstTex);
        Assert.Contains("\\subsection{Living mode}\\label{sec:living-mode}\n\nThis is a living review (PRISMA-LSR item L1).", firstTex.ReplaceLineEndings("\n"));
        Assert.Contains(PrismaLsrChecklist.Caption, firstTex);
        Assert.DoesNotContain(LivingMethodText.ChangesCaption, firstTex);
        using var updateZip = new MemoryStream();
        Assert.True(engine.WriteWorkspaceArchive(updateId, updateZip));
        string tex = Entry(updateZip.ToArray(), "main.tex");
        Assert.Contains(LivingPaperText.KindLabel, tex);
        Assert.Contains(": a living systematic review (version 2)", tex);
        Assert.Contains("Version 2 | searched", tex);
        Assert.True(tex.IndexOf(@"\section{Changes in this version}", StringComparison.Ordinal) < tex.IndexOf(@"\section{Introduction}", StringComparison.Ordinal));
        int added = state.Phases.Screening.Count(l => l.Origin != PrismaReviewEngine.OriginEarlierVersion);
        Assert.Contains($"It updates version 1, and its search asked the sources for records from {DateTime.UtcNow.Year} on.", tex);
        Assert.Matches(@"1 new study was included\W*\\cite\{[^}]+\}", tex);
        Assert.Contains($"{parentIncluded} {(parentIncluded == 1 ? "study was" : "studies were")} carried over from earlier versions", tex);
        Assert.Equal(1, added);
        Assert.Contains(LivingPaperText.HistoryCaption, tex);
        Assert.Contains($@"\nolinkurl{{{parentId}}}", tex);
        Assert.Contains("The methods are the same as in version 1 (PRISMA-LSR item L2", tex);
        Assert.Contains(LivingMethodText.ChangesCaption, tex);
        Assert.Contains(PrismaLsrChecklist.Caption, tex);
        var flow = PrismaFlowCounts.From(state);
        Assert.True(flow.IsConsistent);
        Assert.Equal((parentIncluded, 0, parentIncluded + 1), (flow.EarlierIncluded, flow.EarlierRetracted, flow.TotalIncluded));
        Assert.Contains($"Screened in an earlier version (n = {update.ScreenedEarlier})", tex);
        Assert.Contains("New studies included in this update (n = 1)", tex);
        Assert.Contains($"Total studies included in review (n = {parentIncluded + 1})", tex);
        Assert.DoesNotContain("living systematic review", Entry((await RunAsync(ReviewMethod.SystematicKey)).Zip, "main.tex"));
    }

    [Fact]
    public async Task AnUpdateThatFindsNothingNewIsAMinorVersionWithAShortNote()
    {
        var (first, parentId, zip) = await RunAsync(LivingProfile.Key);
        int parentIncluded = first.LoadState(parentId)!.Phases.Screening.Count(l => l.Decision == "Included");
        int extractions = _extractions;

        var (engine, quietId, state) = await UpdateAsync(parentId);
        Assert.Equal(("1", "1.1", true), (state.LivingUpdate!.ParentVersion, state.LivingUpdate.Version, state.LivingUpdate.Quiet));
        Assert.Equal(extractions, _extractions);
        Assert.Empty(state.Extractions);
        using var quietZip = new MemoryStream();
        Assert.True(engine.WriteWorkspaceArchive(quietId, quietZip));
        string tex = Entry(quietZip.ToArray(), "main.tex");
        Assert.Contains(LivingNoteText.KindLabel, tex);
        Assert.Contains(": a living systematic review (version 1.1)", tex);
        Assert.Contains(@"\section{" + LivingNoteText.WhyHeading + "}", tex);
        Assert.Contains("The findings of version 1 stand.", tex);
        Assert.Contains("No new record was left to screen, so none was included.", tex);
        Assert.Contains("1 update in a row has included no new study; the review retires after 3 such updates.", tex);
        Assert.Contains($"Total studies included in review (n = {parentIncluded})", tex);
        Assert.Contains(LivingMethodText.ChangesCaption, tex);
        Assert.DoesNotContain(@"\section{Introduction}", tex);

        var (_, _, second) = await UpdateAsync(quietId);
        Assert.Equal(("1.1", "1.2", true), (second.LivingUpdate!.ParentVersion, second.LivingUpdate.Version, second.LivingUpdate.Quiet));
        second.Living = second.Living! with { RetireAfterQuietUpdates = 2 };
        Assert.True(LivingNoteText.Retires(second));
        Assert.StartsWith("With this update, 2 updates in a row have included no new study", LivingNoteText.Sections(second, "")[2].Text);
    }

    private async Task<(PrismaReviewEngine Engine, Guid RunId, ReviewState State)> UpdateAsync(Guid parentRun, params AcademicPaper[] extra)
    {
        var engine = Engine(extra);
        var runId = Guid.NewGuid();
        var parent = await engine.SeedUpdateAsync(parentRun, runId);
        Assert.True(parent.Accepted, string.Join(" ", parent.Problems));
        await engine.RunReviewAsync(runId, LivingUpdate.RequestFor(parent.Ledger!) with { DualScreening = false });
        return (engine, runId, engine.LoadState(runId)!);
    }

    [Fact]
    public async Task AnUploadedArchiveIsCheckedAtOnceAndARetiredReviewIsRefused()
    {
        var engine = Engine();
        var parentId = Guid.NewGuid();
        await engine.RunReviewAsync(parentId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 3,
            SelectedSources: new[] { "arxiv" }, DualScreening: false, Method: LivingProfile.Key, Living: new LivingPlan("quarterly", null, 1)));
        using var zip = new MemoryStream();
        Assert.True(engine.WriteWorkspaceArchive(parentId, zip));
        zip.Position = 0;
        var parent = engine.CheckParent(zip);
        Assert.True(parent.Accepted, string.Join(" ", parent.Problems));

        // The run folder is gone, as after seven days; the owner brings the archive back.
        Directory.Delete(Path.Join(_root, "runs", parentId.ToString("N")), recursive: true);
        var updateId = Guid.NewGuid();
        zip.Position = 0;
        Assert.True((await engine.SeedUpdateAsync(zip, updateId)).Accepted);
        await engine.RunReviewAsync(updateId, LivingUpdate.RequestFor(parent.Ledger!) with { DualScreening = false });
        Assert.Equal(("1", "1.1"), (engine.LoadState(updateId)!.LivingUpdate!.ParentVersion, engine.LoadState(updateId)!.LivingUpdate!.Version));

        using var quietZip = new MemoryStream();
        Assert.True(engine.WriteWorkspaceArchive(updateId, quietZip));
        quietZip.Position = 0;
        Assert.Equal(new[] { PrismaReviewEngine.RetiredProblem }, engine.CheckParent(quietZip).Problems);
    }

    [Fact]
    public async Task AnArchiveThatWasChangedNotListedOrNotLivingIsRefused()
    {
        var (engine, _, zip) = await RunAsync(LivingProfile.Key);

        Assert.Contains("This site did not make this archive as a living review, so it cannot be its next version.",
            LivingParent.Check(new MemoryStream(zip), LivingVersionStore.None).Problems);
        var changed = LivingParent.Check(new MemoryStream(Replace(zip, "protocol.md", "an edited protocol")), engine.LivingVersions);
        Assert.Contains("The archive was changed after it was made, so it cannot be the start of an update.", changed.Problems);
        Assert.False(changed.Accepted);
        Assert.Equal(new[] { "The file is not an archive this site can read." },
            LivingParent.Check(new MemoryStream(Encoding.UTF8.GetBytes("not a zip")), engine.LivingVersions).Problems);

        var (systematicEngine, systematicId, systematic) = await RunAsync(ReviewMethod.SystematicKey);
        Assert.Equal(new[] { "That run is not a finished living review on this server." }, (await systematicEngine.SeedUpdateAsync(systematicId, Guid.NewGuid())).Problems);
        Assert.False(systematicEngine.LivingVersions.Knows(systematicId, RunManifest.SelfSha256(Entry(systematic, "manifest.json"))));
        var notLiving = LivingParent.Check(new MemoryStream(systematic), systematicEngine.LivingVersions);
        Assert.Contains("The archive is not a living review.", notLiving.Problems);
        Assert.Contains("The archive's ledger is not a living review's.", notLiving.Problems);
        await Assert.ThrowsAsync<InvalidOperationException>(() => LivingParent.SeedAsync(new MemoryStream(systematic), notLiving, _root));
    }

    [Theory]
    [InlineData("{\"Versions\":[]}", true)]
    [InlineData("{\"Versions\":[{\"RunId\":\"6f1c3c4e-0d6b-4b1a-9c55-0c2f1b7a9e11\",\"Version\":\"2.1\",\"StartedUtc\":\"2026-12-09T10:00:00Z\",\"ManifestSha256\":\"" + Sha + "\"}]}", true)]
    [InlineData("{\"Versions\":[{\"RunId\":\"00000000-0000-0000-0000-000000000000\",\"Version\":\"1\",\"StartedUtc\":\"2026-12-09T10:00:00Z\",\"ManifestSha256\":\"" + Sha + "\"}]}", false)]
    [InlineData("{\"Versions\":[{\"RunId\":\"6f1c3c4e-0d6b-4b1a-9c55-0c2f1b7a9e11\",\"Version\":\"one\",\"StartedUtc\":\"2026-12-09T10:00:00Z\",\"ManifestSha256\":\"" + Sha + "\"}]}", false)]
    [InlineData("{\"Versions\":[{\"RunId\":\"6f1c3c4e-0d6b-4b1a-9c55-0c2f1b7a9e11\",\"Version\":\"1\",\"StartedUtc\":\"2026-12-09T10:00:00Z\",\"ManifestSha256\":\"ABC\"}]}", false)]
    [InlineData("not json", false)]
    public void TheChainOfEarlierVersionsIsReadAsData(string json, bool readable) =>
        Assert.Equal(readable, LivingChain.Parse(json) != null);

    private const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static string Entry(byte[] zip, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    private static byte[] Replace(byte[] zip, string name, string content)
    {
        var copy = new MemoryStream();
        copy.Write(zip);
        using (var archive = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(name)!.Delete();
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(content);
        }
        return copy.ToArray();
    }
}
