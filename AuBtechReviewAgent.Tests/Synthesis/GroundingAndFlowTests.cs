using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using FsCheck;
using FsCheck.Fluent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

public class GroundingAndFlowTests
{
    [Fact]
    public void EveryIncludedPaperIsRepresentedEvenWhenOnePdfIsLong()
    {
        var longPaper = new ReferencedPaper(1, "long", "Long paper", "Long abstract.",
            Enumerable.Range(1, 80).Select(i => new DocumentChunk("long", i, $"chunk {i} about agent loops")).ToList());
        var shortPaper = new ReferencedPaper(2, "short", "Short paper", "Short abstract about safety.", Array.Empty<DocumentChunk>());

        string context = GroundingContextBuilder.Build(new[] { longPaper, shortPaper }, "agent loops safety", totalChunkBudget: 40);

        Assert.Contains("[Reference 2] Short paper", context);
        Assert.Contains("Short abstract about safety.", context);
        Assert.Contains("Full text was not available", context);
        Assert.Equal(20, context.Split('\n').Count(l => l.StartsWith("[Reference 1, page")));
    }

    [Fact]
    public void MostRelevantChunksAreChosenAndKeptInPageOrder()
    {
        var chunks = new List<DocumentChunk>
        {
            new("p", 1, "introduction and background"),
            new("p", 2, "fault tolerance in agent orchestration loops"),
            new("p", 3, "acknowledgements"),
            new("p", 4, "orchestration loops recover from agent faults"),
        };

        var chosen = GroundingContextBuilder.SelectChunks(chunks, TextRelevance.Terms("agent orchestration loops fault"), 2);

        Assert.Equal(new[] { 2, 4 }, chosen.Select(c => c.PageNumber));
    }

    private static ReviewState ConsistentState()
    {
        var state = new ReviewState();
        state.SearchLogs.Add(new PlatformSearchLog { SourceName = "arXiv API", PapersFound = 7 });
        state.SearchLogs.Add(new PlatformSearchLog { SourceName = "IEEE Xplore API", PapersFound = 3 });
        var s = state.Stats;
        s.TotalIdentified = 10; s.DuplicatesRemoved = 2; s.OutsideDateRange = 1; s.CappedBeyondMaxResults = 1;
        s.Screened = 6; s.FailedPeerReviewCheck = 1; s.Excluded = 2; s.Included = 3; s.FullTextRetrieved = 2;
        return state;
    }

    private const int Ledgers = 300;

    private static void Balances(ReviewState state)
    {
        var flow = PrismaFlowCounts.From(state);
        Assert.True(flow.IsConsistent);
        Assert.Equal(flow.IdentifiedBySource.Sum(x => x.Count) + flow.IdentifiedViaCitations, flow.Identified);
        Assert.Equal(Math.Max(0, state.Stats.Included - state.Stats.FullTextRetrieved), flow.AbstractOnly + flow.NoText);
    }

    private static void Unbalanced(ReviewState state)
    {
        var flow = PrismaFlowCounts.From(state);
        flow.Identified++;
        Assert.False(flow.IsConsistent);
        flow.Identified--;
        flow.Included++;
        Assert.False(flow.IsConsistent);
    }

    private static int N(string text, string box) => LedgerGen.Number(text, Regex.Escape(box) + @" \(n = (\d+)\)");

    private static int Optional(string text, string box) => text.Contains(box + " (n = ", StringComparison.Ordinal) ? N(text, box) : 0;

    private static void PrintsTheLedger(ReviewState state)
    {
        var s = state.Stats;
        string tikz = PrismaFlowDiagram.ToTikz(PrismaFlowCounts.From(state));
        string idBox = tikz.Split('\n').Single(l => l.Contains("(id)", StringComparison.Ordinal) && l.StartsWith(@"\node", StringComparison.Ordinal));
        var idNumbers = Regex.Matches(idBox, @"\(n = (\d+)\)").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal(s.TotalIdentified, idNumbers[0]);
        Assert.Equal(idNumbers[0], idNumbers.Skip(1).Sum());

        int removed = N(tikz, "Duplicates") + Optional(tikz, "Outside year range") + Optional(tikz, "Over per-source cap") + Optional(tikz, "Not peer reviewed") + Optional(tikz, "Screening failed");
        int screened = N(tikz, "Records screened"), meetsNot = N(tikz, "Did not meet criteria"), included = N(tikz, "Studies included in review");
        int excluded = meetsNot + Optional(tikz, "Retracted");
        Assert.Equal((PrismaFlowCounts.ScreenedByModel(s), s.Included), (screened, included));
        Assert.Equal(idNumbers[0], removed + screened);
        Assert.Equal(screened, excluded + included);
        // The run page's funnel and the API's status count as the paper does (#1264).
        var live = PrismaFlowCounts.FromStats(s);
        Assert.Equal((screened, removed, included), (live.Screened, live.RemovedBeforeScreening, live.Included));
        var api = ReviewCounts.From(s);
        Assert.Equal((s.TotalIdentified, screened, included), (api.Identified, api.Screened, api.Included));
        Assert.Equal(api.Screened, api.Excluded + api.Included);
        int unspecified = state.Phases.Screening.Count(l => l.Decision == "Excluded" && (string.IsNullOrWhiteSpace(l.ExclusionReason) || l.ExclusionReason == ExclusionReasons.Unspecified));
        Assert.Equal(meetsNot, Regex.Matches(tikz, @"\\quad [^\\]* \(n = (\d+)\)").Sum(m => int.Parse(m.Groups[1].Value)) + unspecified);
        Assert.Equal(included, N(tikz, "Reports sought for retrieval"));
        Assert.Equal(included, N(tikz, "Reports assessed for eligibility"));
        Assert.Equal(included - s.FullTextRetrieved, N(tikz, PrismaFlowDiagram.NotRetrievedBox));
        Assert.Equal(included, N(tikz, "full text used") + N(tikz, "abstract only"));

        string methods = MethodsSectionWriter.SelectionProcess(s.FailedPeerReviewCheck > 0, s);
        var of = Regex.Match(methods, @"Of (\d+) records? screened, (\d+) (?:was|were) included and (\d+) excluded\.");
        Assert.True(of.Success, methods);
        Assert.Equal(screened, int.Parse(of.Groups[1].Value));
        Assert.Equal(screened, int.Parse(of.Groups[2].Value) + int.Parse(of.Groups[3].Value));
        if (ExclusionReasons.Sentence(state.Phases.Screening) is { } reasons)
            Assert.Equal(excluded - Optional(tikz, "Retracted"), LedgerGen.Number(reasons, @"at screening \((\d+) records?\)"));
    }

    [Fact]
    public void FlowCountsAddUp()
    {
        var flow = PrismaFlowCounts.From(ConsistentState());
        Assert.True(flow.IsConsistent);
        Assert.Equal(1, flow.AbstractOnly);
        Assert.Equal(2, flow.IdentifiedBySource.Count);
        Balances(ConsistentState());
        FsFuzz.Check(nameof(FlowCountsAddUp), LedgerGen.Ledgers, l => Balances(l.State), Ledgers, l => l.ToString());
    }

    [Fact]
    public void FlowCountsDetectAMismatch()
    {
        var state = ConsistentState();
        state.Stats.TotalIdentified = 12;
        Assert.False(PrismaFlowCounts.From(state).IsConsistent);
        FsFuzz.Check(nameof(FlowCountsDetectAMismatch), LedgerGen.Ledgers, l => Unbalanced(l.State), Ledgers, l => l.ToString());
    }

    [Fact]
    public void FlowDiagramShowsTheNumbers()
    {
        string tikz = PrismaFlowDiagram.ToTikz(PrismaFlowCounts.From(ConsistentState()));

        Assert.Contains("Records identified from databases (n = 10)", tikz);
        Assert.Contains("arXiv API (n = 7)", tikz);
        Assert.Contains("Duplicates (n = 2)", tikz);
        Assert.Contains("Not peer reviewed (n = 1)", tikz);
        Assert.Contains("Records screened (n = 5)", tikz);
        Assert.True(tikz.IndexOf("Not peer reviewed", StringComparison.Ordinal) < tikz.IndexOf("Records screened", StringComparison.Ordinal));
        Assert.Contains("Studies included in review (n = 3)", tikz);
        Assert.Contains("abstract only (n = 1)", tikz);
        FsFuzz.Check(nameof(FlowDiagramShowsTheNumbers), LedgerGen.Ledgers, l => PrintsTheLedger(l.State), Ledgers, l => l.ToString());
    }

    [Fact]
    public void FlowDiagramEscapesSourceNamesAndReasonsWithTheSharedEscape()
    {
        // Issue #538: the hand-written escape left a backslash, braces, "^" and "~" as LaTeX.
        var flow = new PrismaFlowCounts
        {
            IdentifiedBySource = { (@"Evil\input{/etc/passwd}", 2) },
            ExcludedAtScreening = 1, ExcludedByReason = { ("Off topic ^^5c & 50% ~", 1) },
        };
        string tikz = PrismaFlowDiagram.ToTikz(flow);

        Assert.Contains(PaperLatex.Escape(@"Evil\input{/etc/passwd}") + " (n = 2)", tikz);
        Assert.Contains(@"\quad " + PaperLatex.Escape("Off topic ^^5c & 50% ~") + " (n = 1)", tikz);
        Assert.DoesNotContain(@"\input{", tikz);
        Assert.DoesNotContain("^^5c", tikz);
    }

    [Fact]
    public void FlowDiagramHasTheRetrievalAndEligibilityBoxesAndSaysNoneIsExcludedOnFullText()
    {
        string tikz = PrismaFlowDiagram.ToTikz(PrismaFlowCounts.From(ConsistentState()));

        // PRISMA 2020 item 16a: every included study's report is sought, one had no readable full text and was kept.
        Assert.Contains("Reports sought for retrieval (n = 3)", tikz);
        Assert.Contains("Full text not retrieved, so assessed on the abstract (n = 1)", tikz);
        Assert.DoesNotContain("Reports not retrieved", tikz);
        Assert.Contains("Reports assessed for eligibility (n = 3)", tikz);
        Assert.Contains("on title and abstract at screening", tikz);
        Assert.Contains("Reports excluded (n = 0)", tikz);
        Assert.Contains("Reports of included studies (n = 3)", tikz);
        // The boxes run in PRISMA's order, one arrow into each.
        Assert.True(tikz.IndexOf("(screened) -- (sought)", StringComparison.Ordinal) > 0);
        Assert.True(tikz.IndexOf("(sought) -- (assessed)", StringComparison.Ordinal) > 0);
        Assert.True(tikz.IndexOf("(assessed) -- (included)", StringComparison.Ordinal) > 0);

        // Issue #1183: a study with no abstract and no full text was not read from its abstract.
        var state = ConsistentState();
        state.Extractions.Add(new StudyExtraction { ReferenceNumber = 3, EvidenceBasis = StudyExtractor.NoText });
        var noText = PrismaFlowCounts.From(state);
        Assert.Equal((0, 1), (noText.AbstractOnly, noText.NoText));
        string withNoText = PrismaFlowDiagram.ToTikz(noText);
        Assert.Contains("Full text not retrieved, so assessed on the abstract (n = 0)\\\\ No abstract either, so nothing was read (n = 1)", withNoText);
        Assert.Contains("abstract only (n = 0); no text (n = 1)", withNoText);
    }

    [Fact]
    public void ReportsNotRetrievedGiveTheirReasonsOnlyWhenTheReasonsAddUp()
    {
        var state = ConsistentState();
        state.FullTextSources["p1"] = "none (download failed: 403 Forbidden)";
        state.FullTextSources["p2"] = "unpaywall";
        var flow = PrismaFlowCounts.From(state);

        Assert.Equal(new[] { ("Download failed", 1) }, flow.NotRetrievedByReason);
        Assert.Contains(@"Full text not retrieved, so assessed on the abstract (n = 1):\\ Download failed (n = 1)}", PrismaFlowDiagram.ToTikz(flow));

        // A run that recorded a reason for more studies than were read from the abstract shows the count alone.
        state.FullTextSources["p3"] = "none (no open-access copy known)";
        Assert.Empty(PrismaFlowCounts.From(state).NotRetrievedLines());
        Assert.Matches(@"assessed on the abstract \(n = \d+\)\};", PrismaFlowDiagram.ToTikz(PrismaFlowCounts.From(state)));
        Assert.Equal(new[] { ("Download failed", 1), ("No open-access copy known", 1) }, PrismaFlowCounts.NotRetrievedReasons(state.FullTextSources.Values));
        FsFuzz.Check(nameof(ReportsNotRetrievedGiveTheirReasonsOnlyWhenTheReasonsAddUp), FullTextSourceLists, ReasonsAddUp, Ledgers, s => string.Join(" | ", s));
    }

    private static readonly string[] FullTextSources =
    {
        "none (download failed: 403)", "none (download failed: 404)", "none (paywall)", "none", "none ()", "none (no open-access copy known)",
        "arXiv PDF", "unpaywall", "publisher HTML",
    };

    private static readonly Arbitrary<List<string>> FullTextSourceLists = Arb.From(Gen.ListOf(Gen.Elements(FullTextSources)).Select(l => l.ToList()));

    private static void ReasonsAddUp(List<string> sources)
    {
        var reasons = PrismaFlowCounts.NotRetrievedReasons(sources);
        Assert.Equal(sources.Count(s => s.StartsWith("none", StringComparison.Ordinal)), reasons.Sum(r => r.Count));
        Assert.Equal(reasons.Select(r => r.Reason).Distinct().Count(), reasons.Count);
        Assert.Equal(reasons.Select(r => r.Count).OrderByDescending(n => n), reasons.Select(r => r.Count));
        Assert.All(reasons, r => Assert.True(r.Count > 0 && char.IsUpper(r.Reason[0])));
    }

    [Fact]
    public void ExpiredRunFoldersAreDeletedButRecentAndActiveOnesAreKept()
    {
        string store = Path.Join(Path.GetTempPath(), "store-" + Guid.NewGuid().ToString("N"));
        Guid oldRun = Guid.NewGuid(), activeOldRun = Guid.NewGuid(), recentRun = Guid.NewGuid();
        try
        {
            foreach (var id in new[] { oldRun, activeOldRun, recentRun })
            {
                string dir = Path.Join(store, id.ToString("N"));
                Directory.CreateDirectory(dir);
                string file = Path.Join(dir, "transparent-process.json");
                File.WriteAllText(file, "{}");
                DateTime stamp = id == recentRun ? DateTime.UtcNow.AddDays(-1) : DateTime.UtcNow.AddDays(-10);
                File.SetLastWriteTimeUtc(file, stamp);
                Directory.SetLastWriteTimeUtc(dir, stamp);
            }

            int deleted = SessionCleanupWorker.PurgeExpiredRuns(store, TimeSpan.FromDays(7), DateTime.UtcNow, id => id == activeOldRun);

            Assert.Equal(1, deleted);
            Assert.False(Directory.Exists(Path.Join(store, oldRun.ToString("N"))));
            Assert.True(Directory.Exists(Path.Join(store, activeOldRun.ToString("N"))));
            Assert.True(Directory.Exists(Path.Join(store, recentRun.ToString("N"))));
        }
        finally
        {
            TestFolders.TryDelete(store);
        }
    }

    [Fact]
    public void AFreshlyRewrittenLedgerKeepsAnOldFolderAlive()
    {
        string dir = Path.Join(Path.GetTempPath(), "run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Join(dir, "transparent-process.json");
            File.WriteAllText(file, "{}");
            Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow.AddDays(-30));

            Assert.True(SessionCleanupWorker.LastActivityUtc(dir) > DateTime.UtcNow.AddMinutes(-5));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
