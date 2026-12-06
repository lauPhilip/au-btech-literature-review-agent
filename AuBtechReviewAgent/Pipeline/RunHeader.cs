using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The header of a run folder (run.json): which module made the run, from which card, when it started, and how it
// ended. It is written when the run starts (stage "Queued") and again when it ends (its final stage); the live stage
// of a running review stays in the module's ledger. It is the first file in the folder, so code that only needs to
// list, open, clean up or redirect a run reads this small file and never has to understand a module's own ledger.
// CancelledUtc and CancelReason (the owner's reason, kept as data) are left out of run.json for a run not cancelled.
//
// Runs made before modules existed have no run.json; they were all systematic reviews, so they read as one. A folder
// whose run.json cannot be read reads the same way, since the folder's own ledger is still intact; a missing folder
// reads as null.
public sealed record RunHeader(
    Guid RunId,
    string Module,
    string Card,
    DateTime StartedUtc,
    string Stage = "",
    DateTime? CompletedUtc = null)
{
    public const string FileName = "run.json";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? CancelledUtc { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CancelReason { get; init; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static Task WriteAsync(string runFolder, RunHeader header) =>
        SafeFile.WriteAllTextAsync(Path.Join(runFolder, FileName), header.ToJson());

    public static RunHeader? Read(string runFolder, Guid runId)
    {
        if (!Directory.Exists(runFolder)) return null;
        string path = Path.Join(runFolder, FileName);
        if (File.Exists(path))
        {
            try
            {
                var header = JsonSerializer.Deserialize<RunHeader>(File.ReadAllText(path), Json);
                if (header != null && !string.IsNullOrWhiteSpace(header.Module)) return header;
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                AppLog.For(nameof(RunHeader)).LogDebug("The run.json of {RunId} could not be read ({Message}); it reads as an older run.",
                    runId, PrismaReviewEngine.SanitizeLogMessage(ex.Message));
            }
        }
        return new RunHeader(runId, ReviewModules.Default.Key, ReviewMethod.SystematicKey, Directory.GetCreationTimeUtc(runFolder));
    }
}
