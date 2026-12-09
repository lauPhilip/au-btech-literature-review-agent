using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Starts a lean grey literature review from a complete plan (docs/roadmap/grey-review.md, step W-2), and keeps its
// planning record, web-plan.json: the plan and the protocol's fingerprint. It claims the run folder (the edit key goes to
// the browser only), then writes run.json (module "multivocal", card "grey"), the protocol and the plan, in that order
// and before anything is searched. A plan that is incomplete, or whose text reads like instructions the person has not
// confirmed, is refused with an ArgumentException; the flags are worked out here again from the plan as typed, so the
// browser cannot leave one out. The plan file's name tells a web run from one planned with Garousi's method
// (multivocal-plan.json), so older runs keep their pages. Proposing search strings goes through WebStringProposer with
// the server's model and does not touch any run.
public sealed record PlannedWebRun(Guid RunId, WebReviewPlan Plan, string ProtocolSha256, DateTime CreatedUtc);

public sealed class WebReviewPlanner
{
    public const string PlanFile = "web-plan.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly RunStore _runs;
    private readonly Func<IChatCompletionService>? _chat;

    public WebReviewPlanner(RunStore runs, Func<IChatCompletionService>? chat = null)
    {
        _runs = runs;
        _chat = chat;
    }

    public string ScreeningModel { get; init; } = "";

    public bool CanPropose => _chat != null;

    public Task<IReadOnlyList<string>> ProposeAsync(string question) =>
        _chat == null ? throw new InvalidOperationException("No model is set up on this server.") : WebStringProposer.ProposeAsync(_chat(), question);

    public string Protocol(WebReviewPlan plan, Guid runId, DateTime createdUtc) => WebProtocolText.Write(plan, runId, createdUtc, ScreeningModel);

    public static bool IsWebRun(string folder) => File.Exists(Path.Join(folder, PlanFile));

    public async Task<(Guid RunId, string EditKey)> CreateAsync(WebReviewPlan plan, IReadOnlyList<string>? confirmedFlags = null)
    {
        var flags = plan.Flags().Select(f => f.ToString()).ToList();
        plan.Normalized();
        var problems = plan.Problems();
        if (problems.Count > 0) throw new ArgumentException(string.Join(" ", problems));
        if (flags.Count > 0 && (confirmedFlags == null || !flags.SequenceEqual(confirmedFlags)))
            throw new ArgumentException("Some of your text reads like instructions to the language model. Confirm it, or change it.");
        plan.InputFlags = flags;

        var runId = Guid.NewGuid();
        string editKey = _runs.ClaimRun(runId);
        string folder = _runs.FolderOf(runId);
        var now = DateTime.UtcNow;

        await RunHeader.WriteAsync(folder, new RunHeader(runId, "multivocal", "grey", now, MultivocalPlanner.StagePlanned));
        string protocol = Protocol(plan, runId, now);
        await SafeFile.WriteAllTextAsync(Path.Join(folder, RunStore.ProtocolFile), protocol);
        string sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(protocol))).ToLowerInvariant();
        await SafeFile.WriteAllTextAsync(Path.Join(folder, PlanFile), JsonSerializer.Serialize(new PlannedWebRun(runId, plan, sha, now), Json));
        return (runId, editKey);
    }

    public PlannedWebRun? Load(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), PlanFile);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<PlannedWebRun>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }
}
