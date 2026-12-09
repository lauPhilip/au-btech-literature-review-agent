using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Starts a multivocal run from a complete plan, and keeps its planning record (multivocal-plan.json: the answers and
// the protocol's fingerprint). It claims the run folder (the edit key goes to the browser only), then writes run.json,
// the protocol and the plan, in that order and before anything is searched. A plan that is incomplete, or whose text
// has instruction-like phrases (MultivocalPlanGuard) the reviewer has not confirmed, is refused with an
// ArgumentException. The flags are worked out here again from the plan as typed, so the browser cannot leave one out:
// cleaning takes out tag characters, and with them the hidden text the flags must still name.
//
// The stored protocol and the preview on the planning page come from one method with this server's settings, so the two
// cannot differ (the preview used to leave out the seed step). Those settings are the seed step
// (OpenSources:SeedStudies and SeedChainingPerDirection, 0 when off) and the models of the first and the second
// screening (Llm:SecondScreenerModel, #792; empty when one model makes both, and then the protocol says what it always
// said), and the temperature the screenings are planned at (LlmOptions.PlannedTemperature: the model's default for a
// provider that takes none, #1376). A quick development run (MultivocalQuickRun) is kept only when AllowQuickRun is
// set, which Program.cs does only where the multivocal module is a preview (Development); anywhere else the plan's
// QuickRun is cleared.
public sealed record PlannedRun(Guid RunId, MultivocalPlan Plan, string ProtocolSha256, DateTime CreatedUtc);

public sealed class MultivocalPlanner
{
    public const string PlanFile = "multivocal-plan.json";
    public const string StagePlanned = "Planned";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly RunStore _runs;

    public MultivocalPlanner(RunStore runs) => _runs = runs;

    public string Protocol(MultivocalPlan plan, Guid runId, DateTime createdUtc) =>
        MultivocalProtocol.Write(plan, runId, createdUtc, SeedStudies, SeedChainingPerDirection, ScreeningModel, SecondScreenerModel, ScreeningTemperature);

    public int SeedStudies { get; init; }
    public int SeedChainingPerDirection { get; init; }

    public string ScreeningModel { get; init; } = "";
    public string SecondScreenerModel { get; init; } = "";
    public bool AllowQuickRun { get; init; }
    public string ScreeningTemperature { get; init; } = MethodsSectionWriter.ZeroTemperature;

    public async Task<(Guid RunId, string EditKey)> CreateAsync(MultivocalPlan plan, IReadOnlyList<string>? confirmedFlags = null)
    {
        var flags = MultivocalPlanGuard.Lines(plan);
        plan.Normalized();
        if (!AllowQuickRun) plan.QuickRun = false;
        var problems = plan.Problems();
        if (problems.Count > 0) throw new ArgumentException(string.Join(" ", problems));
        if (flags.Count > 0 && (confirmedFlags == null || !flags.SequenceEqual(confirmedFlags)))
            throw new ArgumentException("Some of your text reads like instructions to the language model. Confirm it on the last step, or change it.");
        plan.InputFlags = flags;

        var runId = Guid.NewGuid();
        string editKey = _runs.ClaimRun(runId);
        string folder = _runs.FolderOf(runId);
        var now = DateTime.UtcNow;

        await RunHeader.WriteAsync(folder, new RunHeader(runId, "multivocal", plan.Card, now, StagePlanned));
        string protocol = Protocol(plan, runId, now);
        await SafeFile.WriteAllTextAsync(Path.Join(folder, RunStore.ProtocolFile), protocol);
        string sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(protocol))).ToLowerInvariant();
        await SafeFile.WriteAllTextAsync(Path.Join(folder, PlanFile), JsonSerializer.Serialize(new PlannedRun(runId, plan, sha, now), Json));
        return (runId, editKey);
    }

    public PlannedRun? Load(Guid runId)
    {
        string path = Path.Join(_runs.FolderOf(runId), PlanFile);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<PlannedRun>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }
}
