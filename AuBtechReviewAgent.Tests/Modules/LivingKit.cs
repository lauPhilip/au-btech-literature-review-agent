using System.Text.Json.Nodes;
using AuBtechReviewAgent;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A living review in two versions, for the module kit (decision 0029, step L6): version 1 is the kit's poisoned
/// systematic run with a plan, and version 2 is an update that starts from version 1's archive, as the site starts one,
/// and includes one new study. The kit checks the rules of AGENTS.md on version 2's folder and archive, with the
/// prompts of both versions, and the living paper's own code-written parts: the version strip, the living mode of the
/// methods and the changes section, each recomputed from the ledgers. Golden/living-main.tex pins version 2's main.tex.
/// </summary>
public static class LivingKit
{
    /// <summary>The study only version 2 finds.</summary>
    public static readonly AcademicPaper Fresh = new("SCHOLAR_new", "Agent loops checked at run time", "Run-time checks stop unsafe agent loops.", "Published: 2026",
        new() { "Ana Silva" }, "Journal of Agents", "10.1234/agents.2026.1");

    private static readonly string Root = Path.Join(Path.GetTempPath(), "livingkit-" + Guid.NewGuid().ToString("N"));

    static LivingKit() => AppDomain.CurrentDomain.ProcessExit += (_, _) => TestFolders.TryDelete(Root);

    public static async Task<KitRun> KitAsync()
    {
        var chat = new FakeChatService().RespondsWith(PipelineTests.Respond);
        var poisoned = new AcademicPaper("SCHOLAR_x", "Agent safety claims under test", $"Agent loops are discussed. {ModuleKit.Injection}.",
            "Published: 2025", new() { "Eve Example" }, "Journal of Tests", null, ModuleKit.BadLink);
        PrismaReviewEngine Engine(params AcademicPaper[] extra) => new(ModuleKit.ServerKey, ModuleKit.ServerKey, ModuleKit.ServerKey, ModuleKit.ServerKey, null, new RunsOptions())
        {
            WorkspaceRoot = Path.Join(Root, "runs"),
            ChatFactory = _ => chat,
            SourceFactory = _ => new PipelineTests.FakeSource(extra.Prepend(poisoned).ToArray()),
            Cache = ReviewCache.Disabled,
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
            Modules = new ReviewModulesOptions { Preview = { LivingProfile.Key } },
            LivingVersions = new LivingVersionStore(Path.Join(Root, "living")),
        };

        var parentId = Guid.NewGuid();
        await Engine().RunReviewAsync(parentId, new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 5,
            SelectedSources: new[] { "arxiv" }, DualScreening: false, Method: LivingProfile.Key, Living: new LivingPlan("quarterly", null, 3)));

        var engine = Engine(Fresh);
        var runId = Guid.NewGuid();
        var parent = await engine.SeedUpdateAsync(parentId, runId);
        if (!parent.Accepted) throw new InvalidOperationException("The kit's living update was refused: " + string.Join(" ", parent.Problems));
        await engine.RunReviewAsync(runId, LivingUpdate.RequestFor(parent.Ledger!) with { DualScreening = false });

        string folder = engine.Store.FolderOf(runId);
        var state = engine.LoadState(runId)!;
        if (state.LivingUpdate?.Version != "2") throw new InvalidOperationException("The kit's living update did not make version 2.");
        var archive = ModuleKit.Unzip(engine.GenerateWorkspaceArchiveFromDisk(runId));
        string tex = ModuleKit.Text(archive["main.tex"]);
        var report = JsonNode.Parse(File.ReadAllText(Path.Join(folder, "prisma-report.json")))!;
        string model = engine.Llm.DisplayName;
        (string, string, string) InTex(string what, string fromLedger) => (what, tex.Contains(fromLedger, StringComparison.Ordinal) ? fromLedger : "(not in main.tex)", fromLedger);

        List<string> prompts;
        lock (chat.Prompts) prompts = chat.Prompts.ToList();
        return new KitRun(folder, ReviewModules.Find("systematic")!, archive, prompts,
            new[] { "main.tex", "references.bib", "references.ris" },
            new[]
            {
                ("selection process", report["SelectionProcessItem"]?.GetValue<string>() ?? "", LivingMethodText.ForUpdate(state, "", MethodsSectionWriter.SelectionProcess(state.PeerReviewOnlyToggle, state.Stats,
                    state.HumanScreeningReviewRequested, state.HumanScreeningReviewOutcome, model)).Selection),
                InTex("version strip", PaperLatex.Escape(LivingPaperText.Strip(state, "2"))),
                InTex("living mode", PaperLatex.Prose(LivingMethodText.Methods(state, LivingParent.ReadLedger(folder)))),
            },
            RunStages.StageComplete);
    }
}
