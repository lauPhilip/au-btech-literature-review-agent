using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

#pragma warning disable SKEXP0070
using Microsoft.SemanticKernel.Connectors.MistralAI;

namespace AuBtechReviewAgent;

// The systematic review engine (PRISMA 2020): its settings, its stages, and RunReviewAsync, which runs one review end to
// end. The engine is a singleton shared by every connected user, so progress events carry the run id and each dashboard
// reacts only to its own run. Its logger is a property, not a field, because the engine is created before Program.cs
// sets AppLog.Factory. Without Report:SupportStatement the paper asks the authors for their funding; it never prints
// configuration advice. ChatFactory and SourceFactory are test hooks for the model and the source gateways, and ModelId
// is the default Mistral model, which Llm:Model overrides (kept for tools/ScreeningEval). A run on a provider the caller
// may not use (ModelChoice) is refused before it registers, and gives its place in line back.
//
// A run keeps these rules. Every log line written while it works carries its run id, so a bug report can be matched to
// the server log. Every caller gets the same input checks (ReviewInputGuard, with the preview cards of Modules): text is normalised, a field that is too
// long stops the run before anything is spent, and an admitted run that fails them gives its place in line back. A
// ticked source without a usable key is not queried and is recorded as unavailable, so the report never implies it was
// searched. run.json is written first, since it names the module that owns the folder, and protocol.md before anything
// is searched, so its time and fingerprint predate every result (PRISMA 2020 item 24). Model-heavy phases start only
// with a slot from the RunCoordinator, so at most Runs:MaxConcurrentRuns reviews call the model at once; a run waiting
// for the human screening review holds no slot. With Llm:FastModel set, screenings and citation checks go to it. A
// retracted study is excluded before its full text is read. After the last safe point the run is finished, and a late
// cancel changes nothing. The run's recorder is current for the whole run, so LlmJson keeps the answers it rejects; a
// developer-token run (ServerSourceKeys) keeps every answer, and they are written to llm-answers.json.gz (#627).
public partial class PrismaReviewEngine
{
    private readonly string _globalMistralKey;
    private readonly string _globalElsevierKey;
    private readonly string? _globalIeeeKey;
    private readonly string? _globalScholarKey;
    private readonly string _supportStatement;
    private readonly RunsOptions _runsOptions;

    public RunCoordinator Coordinator { get; }
    public RunsOptions RunsOptions => _runsOptions;

    public event Action<Guid, ReviewStats>? OnProgressUpdated;

    public const string DefaultSupportStatement = PaperDeclarations.ToComplete;

    private string GetWorkspaceFolderPath(Guid sessionId) => Store.FolderOf(sessionId);

    public RunStore Store { get; }

    public string WorkspaceRoot { get => Store.WorkspaceRoot; init => Store.WorkspaceRoot = value; }

    public Func<string, IChatCompletionService>? ChatFactory { get; init; }

    public Func<string, IAcademicSource>? SourceFactory { get; init; }

    private string GetStateFilePath(Guid sessionId) => 
        Path.Join(GetWorkspaceFolderPath(sessionId), "transparent-process.json");

    private string GetReportFilePath(Guid sessionId) => 
        Path.Join(GetWorkspaceFolderPath(sessionId), "prisma-report.json");

    public OpenSourcesOptions OpenSources { get; init; } = new();

    public RunMetricsStore MetricsStore { get; init; } = RunMetricsStore.Disabled;

    public ReviewCache Cache { get; init; } = ReviewCache.Disabled;

    public ReviewModulesOptions Modules { get; init; } = new();

    public LivingVersionStore LivingVersions { get; init; } = LivingVersionStore.None;

    private static ILogger _log => AppLog.For<PrismaReviewEngine>();

    public PrismaReviewEngine(string mistralApiKey, string elsevierApiKey, string? ieeeApiKey = null, string? scholarApiKey = null, string? supportStatement = null, RunsOptions? runsOptions = null)
    {
        _runsOptions = runsOptions ?? new RunsOptions();
        Coordinator = new RunCoordinator(_runsOptions);
        Store = new RunStore(string.IsNullOrWhiteSpace(_runsOptions.Root) ? Path.Join(Directory.GetCurrentDirectory(), "WorkspaceStore") : Path.GetFullPath(_runsOptions.Root), _runsOptions, Coordinator.IsActive);
        _globalMistralKey = mistralApiKey;
        _globalElsevierKey = elsevierApiKey;
        _globalIeeeKey = ieeeApiKey;
        _globalScholarKey = scholarApiKey;
        _supportStatement = string.IsNullOrWhiteSpace(supportStatement) ? DefaultSupportStatement : supportStatement.Trim();
    }

    public const string ModelId = "mistral-large-latest";

    public bool IsRunActive(Guid runId) => Coordinator.IsActive(runId);

    public bool SubmitScreeningReview(Guid runId, IReadOnlyList<ScreeningOverride> decisions, string? editKey = null) =>
        CanEdit(runId, editKey) && Coordinator.SubmitScreeningReview(runId, decisions);

    public bool IsAwaitingScreeningReview(Guid runId) => Coordinator.IsAwaitingScreeningReview(runId);

    public async Task RunReviewAsync(Guid sessionId, ReviewRequest request)
    {
        using var logScope = _log.BeginScope(new Dictionary<string, object> { ["RunId"] = sessionId });

        var inputCheck = ReviewInputGuard.Check(request, Modules);
        if (!inputCheck.IsValid)
        {
            Coordinator.Withdraw(sessionId);
            throw new ArgumentException(string.Join(" ", inputCheck.Errors));
        }
        request = inputCheck.Request;

        var model = ChooseModel(request.UserKeys);
        if (model.Refused)
        {
            Coordinator.Withdraw(sessionId);
            throw new ArgumentException(model.Refusal);
        }
        UseModel(model);
        var stop = Coordinator.Register(sessionId);
        var (_, activeElsevier, activeIeee, activeScholar) = ResolveKeys(request.UserKeys);

        IChatCompletionService innerChat = ChatFactory != null ? ChatFactory(model.Key) : LlmFactory.CreateForReview(Llm, model.Key, _runsOptions.MaxConcurrentRuns);
        var chat = new RecordingChatCompletionService(innerChat, Llm.Model, stop: stop, keepAllAnswers: request.UserKeys?.ServerSourceKeys == true);
        using var recording = LlmRecording.Begin(chat);

        int yearFrom = request.YearFrom, yearTo = request.YearTo;
        if (yearFrom > 0 && yearTo > 0 && yearFrom > yearTo) (yearFrom, yearTo) = (yearTo, yearFrom);

        var selectedKeys = SelectedSourceKeys(request);
        var availability = GetSourceAvailability(request.UserKeys);

        var ctx = new RunContext
        {
            RunId = sessionId,
            Request = request,
            Chat = chat,
            Workspace = GetWorkspaceFolderPath(sessionId),
            Stop = stop,
            State = new ReviewState
            {
                SearchQuery = request.Query,
                PeerReviewOnlyToggle = request.PeerReviewOnly,
                SynthesisTargetDirective = request.SynthesisDirective,
                ReviewObjective = request.Objective,
                ResearchQuestions = request.ResearchQuestions?.ToList() ?? new List<string>(),
                Frame = request.Frame,
                InclusionCriteria = request.Inclusion,
                ExclusionCriteria = request.Exclusion,
                ArtifactKind = ArtifactKinds.Normalize(request.ArtifactKind),
                Method = ReviewMethods.Find(request.Method)?.Key ?? ReviewMethod.SystematicKey,
                SelectedSources = selectedKeys,
                ArxivCategories = selectedKeys.Contains("arxiv") ? request.ArxivCategories?.ToList() ?? new() : new(),
                MaxResultsPerSource = request.MaxResultsPerSource,
                YearFrom = yearFrom,
                YearTo = yearTo,
                YearReason = RapidProfile.Applies(request) ? request.YearReason : null,
                Audience = RapidProfile.Applies(request) && !string.IsNullOrWhiteSpace(request.Audience) ? request.Audience.Trim() : null,
                Living = LivingProfile.Applies(request) ? LivingProfile.PlanOf(request) : null,
                ScreeningPrompt = LivingProfile.Applies(request) ? ScreeningPromptVersion : null,
                HumanScreeningReviewRequested = request.HumanScreeningReview,
                BlindSampleRequested = request.BlindScreeningSample,
                DualScreeningRequested = request.DualScreening,
                CitationChainingRequested = request.CitationChaining,
                InputFlags = inputCheck.Flags.Select(f => f.ToString()).ToList(),
                Stats = new ReviewStats
                {
                    RunStartedUtc = DateTime.UtcNow,
                    ProgressPlan = RunProgress.Plan(request.CitationChaining, request.HumanScreeningReview || request.BlindScreeningSample),
                },
            }
        };
        ctx.Earlier = LoadEarlierVersion(ctx.Workspace, request);
        foreach (var key in selectedKeys)
        {
            if (!availability.TryGetValue(key, out bool ok) || !ok) { ctx.State.UnavailableSources.Add(key); continue; }
            ctx.Sources.Add(CreateSource(key, activeElsevier, activeIeee, activeScholar, ctx.State.ArxivCategories, SearchYearsFor(ctx.Earlier, yearFrom, yearTo)));
        }

        Directory.CreateDirectory(ctx.Workspace);
        var header = new RunHeader(sessionId, ReviewModules.ForCard(ctx.State.Method).Key, ctx.State.Method, ctx.State.Stats.RunStartedUtc ?? DateTime.UtcNow, RunStages.StageQueued);
        try
        {
            await RunHeader.WriteAsync(ctx.Workspace, header);
            BeginUpdate(ctx);

            await WriteProtocolAsync(ctx);

            ctx.State.Stats.ProcessingStage = RunStages.StageQueued;
            await PublishAsync(ctx);

            using (await AcquireSlotAsync(ctx))
            {
                ctx.State.Stats.ProcessingStage = RunStages.StageScreening;
                await PublishAsync(ctx);
                await SearchAndScreenAsync(ctx, yearFrom, yearTo);
                Checkpoint(ctx);
                if (request.CitationChaining) await ChainCitationsAsync(ctx, yearFrom, yearTo);
                Checkpoint(ctx);
                FinishDualScreeningStats(ctx);
                await PublishAsync(ctx);
            }

            if (request.BlindScreeningSample)
            {
                await AwaitBlindSampleAsync(ctx);
            }

            if (request.HumanScreeningReview)
            {
                await AwaitScreeningReviewAsync(ctx);
            }

            if (request.ReframeWhenTooFew && TopicReframe.TooFew(ctx.State))
            {
                await AwaitReframeAsync(ctx);
            }

            using (await AcquireSlotAsync(ctx))
            {
                stop.ThrowIfCancellationRequested();
                ctx.State.Stats.ProcessingStage = RunStages.StageSynthesizing;
                await PublishAsync(ctx);
                CarryEarlierStudies(ctx);
                await CheckRetractionsAsync(ctx);
                if (!QuietUpdate(ctx))
                {
                    await RetrieveFullTextsAsync(ctx);
                    Checkpoint(ctx);
                    await SynthesizeAsync(ctx);
                }
                CheckSomeModelCallWorked(ctx);
            }
            Coordinator.Close(sessionId);
            stop.ThrowIfCancellationRequested();

            ctx.State.Stats.ProcessingStage = RunStages.StageComplete;
            ctx.State.Stats.ProgressStep = RunProgress.Done;
            ctx.State.Stats.ProgressFraction = 1;
            ctx.State.Stats.ProgressDetail = "";
            ctx.State.CompletedUtc = DateTime.UtcNow;
            await PublishAsync(ctx);
        }
        catch (Exception ex) when (stop.IsCancellationRequested)
        {
            await EndCancelledAsync(ctx);
            throw new RunCancelledException(ex, stop);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Run {RunId} failed during {Stage}", sessionId, ctx.State.Stats.ProcessingStage);
            ctx.State.Stats.ProcessingStage = RunStages.StageFailed;
            ctx.State.FailureMessage = FailureText(ctx, ex);
            ctx.State.CompletedUtc = DateTime.UtcNow;
            try { await PublishAsync(ctx); }
            catch (Exception publishEx)
            {
                _log.LogWarning("Could not save the ledger of the failed run: {Message}", LogText.Sanitize(publishEx.Message));
            }
            throw;
        }
        finally
        {
            try
            {
                ctx.State.RunSettings = chat.Summarize(RecordingChatCompletionService.AppVersion);
                if (!Llm.ProviderProfile.Tested) ctx.State.RunSettings.UntestedProvider = Llm.ProviderProfile.Label;
                await SaveStateAsync(sessionId, ctx.State);
                await RunHeader.WriteAsync(ctx.Workspace, header with { Stage = ctx.State.Stats.ProcessingStage, CompletedUtc = ctx.State.CompletedUtc,
                    CancelledUtc = ctx.State.CancelledUtc, CancelReason = ctx.State.CancelReason });
                await File.WriteAllTextAsync(Path.Join(ctx.Workspace, "llm-calls.json"),
                    JsonSerializer.Serialize(new { ctx.State.RunSettings, Calls = chat.Calls }, new JsonSerializerOptions { WriteIndented = true }));
                await RunTimeline.WriteAsync(ctx.Workspace, chat.Calls);
                await chat.Answers.WriteAsync(ctx.Workspace);
            }
            catch (Exception ex)
            {
                _log.LogWarning("Run {RunId}: could not write llm-calls.json: {Message}", sessionId, ex.Message);
            }
            if (ctx.State.Stats.ProcessingStage == RunStages.StageComplete)
                await WriteRunMetricsAsync(ctx);
            Coordinator.Unregister(sessionId);
            _lastProgressTicks.TryRemove(sessionId, out _);
            _liveStats.TryRemove(sessionId, out _);
        }
    }
}
