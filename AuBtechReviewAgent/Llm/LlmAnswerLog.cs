using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The text of some of a run's model answers (llm-answers.json.gz), kept so a fault can be debugged and a run replayed
// (#627, decision 0022). llm-calls.json keeps only fingerprints, and a full store of prompts and answers would cost about
// 1.2 MB a run, so this keeps a slice. Every run keeps the answers the code rejected (LlmJson sent the problem back to the
// model, or gave up), with the problem, since those explain most faults. A developer-token run, which is how the
// benchmarks run, also keeps every answer, keyed by its prompt's SHA-256, so it can become a replay fixture. Prompts are
// never kept: code builds them again from the inputs in the archive. An answer is linked to its line in llm-calls.json by
// ResponseSha256; when every answer is kept, a rejected one marks its entry instead of adding a second. A rejected answer
// longer than MaxRejectedChars is cut, and says so. The file is gzipped JSON and is written only when it holds an answer.
// A run that is started more than once (the multivocal module, #1367) passes the answers already in the file as earlier,
// so each start adds its answers after them; TryRead gives none for a file that is missing or cannot be read.
public sealed class LlmAnswerLog
{
    public const string FileName = "llm-answers.json.gz";
    public const string KeptRejected = "rejected";
    public const string KeptAll = "all";
    public const int MaxRejectedChars = 20_000;

    private readonly List<LlmAnswerRecord> _answers = new();
    private readonly object _lock = new();

    public LlmAnswerLog(bool keepAll = false) => KeepAll = keepAll;

    public bool KeepAll { get; }

    public IReadOnlyList<LlmAnswerRecord> Answers
    {
        get { lock (_lock) return _answers.ToList(); }
    }

    public void Answered(string stage, string promptSha256, string responseSha256, string answer)
    {
        if (!KeepAll) return;
        lock (_lock)
            _answers.Add(new LlmAnswerRecord { Stage = stage, PromptSha256 = promptSha256, ResponseSha256 = responseSha256, Answer = answer });
    }

    public void Rejected(string stage, string answer, string problem)
    {
        string hash = RecordingChatCompletionService.Sha256(answer ?? "");
        lock (_lock)
        {
            var kept = _answers.LastOrDefault(a => a.ResponseSha256 == hash && !a.Rejected);
            if (kept != null)
            {
                kept.Rejected = true;
                kept.Problem = problem;
                return;
            }
            bool cut = (answer ?? "").Length > MaxRejectedChars;
            _answers.Add(new LlmAnswerRecord
            {
                Stage = stage, ResponseSha256 = hash, Rejected = true, Problem = problem,
                Answer = cut ? answer![..MaxRejectedChars] : answer ?? "", Cut = cut ? true : null,
            });
        }
    }

    public async Task WriteAsync(string folder, IReadOnlyList<LlmAnswerRecord>? earlier = null)
    {
        var answers = (earlier ?? Array.Empty<LlmAnswerRecord>()).Concat(Answers).ToList();
        if (answers.Count == 0) return;
        var file = new LlmAnswerFile { Kept = KeepAll ? KeptAll : KeptRejected, Answers = answers };
        await using var stream = File.Create(Path.Join(folder, FileName));
        await using var zip = new GZipStream(stream, CompressionLevel.SmallestSize);
        await JsonSerializer.SerializeAsync(zip, file, Options);
    }

    public static LlmAnswerFile? Read(string folder, string fileName = FileName)
    {
        string path = Path.Join(folder, fileName);
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        using var zip = new GZipStream(stream, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<LlmAnswerFile>(zip, Options);
    }

    public static IReadOnlyList<LlmAnswerRecord> TryRead(string folder, string fileName = FileName)
    {
        try { return Read(folder, fileName)?.Answers ?? new List<LlmAnswerRecord>(); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException) { return new List<LlmAnswerRecord>(); }
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };
}

public sealed class LlmAnswerFile
{
    public string Kept { get; set; } = "";
    public List<LlmAnswerRecord> Answers { get; set; } = new();
}

public sealed class LlmAnswerRecord
{
    public string Stage { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PromptSha256 { get; set; }

    public string ResponseSha256 { get; set; } = "";
    public bool Rejected { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Problem { get; set; }

    public string Answer { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Cut { get; set; }
}
