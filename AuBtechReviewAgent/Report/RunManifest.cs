using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AuBtechReviewAgent;

// manifest.json in every download: the SHA-256 fingerprint and size of every file in the archive, plus the run id,
// protocol hash, model and exact app version, for any kind of review. Anyone can recompute the fingerprints (sha256sum,
// or Get-FileHash in PowerShell) and see whether any file was changed after the run. The manifest also carries a
// fingerprint of itself without that field, so it cannot be edited unnoticed either (older manifests without it give
// null). Under EU AI Act Art. 50(2) it says in machine-readable form that the report is AI-generated, and by what.
//
// Checking an uploaded archive compares every file with its fingerprint, fingerprinting each while it is unpacked and
// keeping only manifest.json; changed, missing and added files are listed separately, and every listed file is shown in
// the manifest's order so a reader sees the whole archive (#245). The unpacked files and bytes are counted as they
// come, since the sizes in a zip's own directory can be forged, so a zip bomb stops at the limits rather than in
// memory. A raw source answer whose file no longer has the fingerprint the ledger recorded for it (transparent-process.json,
// SearchLogs) is listed apart, even when the manifest matches the file (issue #1176).
//
// The same file holds protocol.md: the review plan written before the search starts (query, objective, criteria,
// sources, limits, screening setup, models, citation chaining). PRISMA 2020 asks where a protocol can be accessed; this
// is it, with a timestamp and fingerprint that predate every result. A PICOC or SPIDER frame of the question (#1026) is
// listed under the question, every element of its kind, with "not given" for an empty one. The second screening's model (#777) is named only
// when it is another model. Written before the search, it cannot say which strings ran; the search log does (#562), and
// the search strings the model adds are appended afterwards as a dated amendment. A rapid review's search limits and the
// reason for its years are one line, written by RapidLimitsText; a living review's plan is one line, written by
// LivingModeText. Serialised member names stay as they
// are.
public static class RunManifest
{
    public record Entry(string Path, long Bytes, string Sha256);

    public static string Build(Guid runId, ReviewState? state, IReadOnlyList<(string Path, byte[] Content)> files) =>
        Build(runId, state?.ProtocolHash, state?.RunSettings?.Model, files);

    public static string Build(Guid runId, string? protocolHash, string? model, IReadOnlyList<(string Path, byte[] Content)> files) =>
        Build(runId, protocolHash, model, files.Select(f => new Entry(f.Path, f.Content.LongLength, Sha256(f.Content))).ToList());

    public static string Build(Guid runId, string? protocolHash, string? model, IReadOnlyList<Entry> fingerprints)
    {
        var entries = fingerprints.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();

        var body = new Dictionary<string, object?>
        {
            ["RunId"] = runId.ToString(),
            ["ProtocolHash"] = protocolHash,
            ["AppVersion"] = RecordingChatCompletionService.AppVersion,
            ["Model"] = model,
            ["AiGenerated"] = true,
            ["Generator"] = AiMarking.ManifestGenerator(new[] { model }),
            ["CreatedUtc"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            ["HashAlgorithm"] = "SHA-256",
            ["Files"] = entries,
        };
        string withoutSelf = JsonSerializer.Serialize(body);
        body["ManifestSha256"] = Sha256(Encoding.UTF8.GetBytes(withoutSelf));
        return JsonSerializer.Serialize(body, new JsonSerializerOptions { WriteIndented = true });
    }

    public static IReadOnlyList<string> Verify(string manifestJson, IReadOnlyDictionary<string, byte[]> files)
    {
        using var doc = JsonDocument.Parse(manifestJson);
        var mismatches = new List<string>();
        foreach (var e in doc.RootElement.GetProperty("Files").EnumerateArray())
        {
            string path = e.GetProperty("Path").GetString()!;
            string expected = e.GetProperty("Sha256").GetString()!;
            if (!files.TryGetValue(path, out var content) || Sha256(content) != expected) mismatches.Add(path);
        }
        return mismatches;
    }

    public static string Sha256(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    public static string? SelfSha256(string manifestJson)
    {
        try
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(manifestJson)?.AsObject();
            return node != null && node.TryGetPropertyValue("ManifestSha256", out var value) && value is System.Text.Json.Nodes.JsonValue v
                && v.TryGetValue(out string? sha) ? sha : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool? ManifestIsIntact(string manifestJson)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(manifestJson)?.AsObject();
        if (node == null || !node.TryGetPropertyValue("ManifestSha256", out var recorded) || recorded == null) return null;
        node.Remove("ManifestSha256");
        return string.Equals(Sha256(Encoding.UTF8.GetBytes(node.ToJsonString())), recorded.GetValue<string>(), StringComparison.Ordinal);
    }

    public record ArchiveFileStatus(string Path, string Status);

    public record ArchiveCheck(
        bool HasManifest, bool? ManifestIntact, int FilesListed, IReadOnlyList<string> Changed, IReadOnlyList<string> Missing,
        IReadOnlyList<string> NotListed, string? RunId, string? CreatedUtc, string? AppVersion, string? Model, string? ProtocolHash,
        IReadOnlyList<ArchiveFileStatus>? Files = null, IReadOnlyList<string>? RawAnswersChanged = null)
    {
        public bool Unchanged => HasManifest && ManifestIntact != false && Changed.Count == 0 && Missing.Count == 0 && NotListed.Count == 0 && NoRawAnswerDiffers;
        public bool NoRawAnswerDiffers => RawAnswersChanged is not { Count: > 0 };
    }

    public const string LedgerFile = "transparent-process.json";

    public static IReadOnlyList<string> RawAnswersThatDiffer(byte[]? ledgerJson, IReadOnlyDictionary<string, string> archiveHashes)
    {
        var differing = new List<string>();
        if (ledgerJson == null) return differing;
        try
        {
            using var doc = JsonDocument.Parse(ledgerJson);
            if (!doc.RootElement.TryGetProperty("SearchLogs", out var logs) || logs.ValueKind != JsonValueKind.Array) return differing;
            foreach (var log in logs.EnumerateArray())
            {
                string[] names = Split(log, "RawResponseFile"), hashes = Split(log, "RawResponseSha256");
                for (int i = 0; i < Math.Min(names.Length, hashes.Length); i++)
                    if (archiveHashes.TryGetValue(names[i], out var actual) && !string.Equals(actual, hashes[i], StringComparison.OrdinalIgnoreCase)) differing.Add(names[i]);
            }
        }
        catch (JsonException)
        {
            return differing;
        }
        return differing.Distinct(StringComparer.Ordinal).ToList();

        static string[] Split(JsonElement log, string name) => log.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()!.Split("; ", StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
    }

    public const int MaxArchiveEntries = 5000;
    public const long MaxUnpackedBytes = 400L * 1024 * 1024;

    public static ArchiveCheck CheckArchive(Stream zip, long maxUnpackedBytes = MaxUnpackedBytes)
    {
        using var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > MaxArchiveEntries) throw new InvalidDataException($"The archive has more than {MaxArchiveEntries} files.");
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        byte[]? manifestBytes = null, ledgerBytes = null;
        long total = 0;
        var buffer = new byte[81920];
        foreach (var entry in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
        {
            using var source = entry.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var copy = entry.FullName is "manifest.json" or LedgerFile ? new MemoryStream() : null;
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > maxUnpackedBytes) throw new InvalidDataException($"The archive unpacks to more than {maxUnpackedBytes / (1024 * 1024)} MB.");
                hash.AppendData(buffer, 0, read);
                copy?.Write(buffer, 0, read);
            }
            files[entry.FullName] = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (copy != null && entry.FullName == LedgerFile) ledgerBytes = copy.ToArray();
            else if (copy != null) manifestBytes = copy.ToArray();
        }
        var none = Array.Empty<string>();
        if (manifestBytes == null)
            return new ArchiveCheck(false, null, 0, none, none, files.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList(), null, null, null, null, null);

        string manifest = Encoding.UTF8.GetString(manifestBytes);
        using var doc = JsonDocument.Parse(manifest);
        var root = doc.RootElement;
        string? Str(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        var listed = root.GetProperty("Files").EnumerateArray()
            .Select(e => (Path: e.GetProperty("Path").GetString()!, Sha: e.GetProperty("Sha256").GetString()!))
            .ToList();
        var changed = listed.Where(f => files.TryGetValue(f.Path, out var c) && c != f.Sha).Select(f => f.Path).ToList();
        var missing = listed.Where(f => !files.ContainsKey(f.Path)).Select(f => f.Path).ToList();
        var listedPaths = listed.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
        var notListed = files.Keys.Where(k => k != "manifest.json" && !listedPaths.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

        var statuses = listed.Select(f => new ArchiveFileStatus(f.Path,
            !files.TryGetValue(f.Path, out var sha) ? "Missing" : sha == f.Sha ? "Matches" : "Changed")).ToList();
        return new ArchiveCheck(true, ManifestIsIntact(manifest), listed.Count, changed, missing, notListed,
            Str("RunId"), Str("CreatedUtc"), Str("AppVersion"), Str("Model"), Str("ProtocolHash"), statuses, RawAnswersThatDiffer(ledgerBytes, files));
    }
}

public static class ProtocolWriter
{
    public static string Write(Guid runId, ReviewRequest request, IReadOnlyList<string> sourceNames, string model, RunsOptions runs, DateTime createdUtc,
        IReadOnlyList<string>? inputFlags = null, int seedStudies = 0, int seedPerDirection = 0, string? secondScreeningModel = null,
        string temperature = MethodsSectionWriter.ZeroTemperature)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Review protocol");
        sb.AppendLine();
        sb.AppendLine($"Run {runId} — written {createdUtc:yyyy-MM-dd HH:mm:ss} UTC, before any search was run.");
        sb.AppendLine();
        var method = ReviewMethods.Find(request.Method) ?? ReviewMethods.Default;
        sb.AppendLine($"Review type: {method.Name}, reported following {method.Standard} ({method.StandardReference}).");
        sb.AppendLine();
        sb.AppendLine("## Question");
        sb.AppendLine();
        sb.AppendLine($"- Search query: \"{request.Query}\"");
        sb.AppendLine($"- Review objective: {GivenOrNone(request.Objective)}");
        if (request.ResearchQuestions is { Count: > 0 } questions)
            for (int i = 0; i < questions.Count; i++) sb.AppendLine($"- Research question {i + 1} (RQ{i + 1}): {questions[i]}");
        if (request.Frame != null)
            foreach (string line in request.Frame.ProtocolLines()) sb.AppendLine(line);
        sb.AppendLine();
        sb.AppendLine("## Eligibility");
        sb.AppendLine();
        sb.AppendLine($"- Inclusion: {request.Inclusion}");
        sb.AppendLine($"- Exclusion: {GivenOrNone(request.Exclusion)}");
        sb.AppendLine($"- Peer-reviewed only: {(request.PeerReviewOnly ? "yes" : "no")}");
        sb.AppendLine($"- Publication years: {(request.YearFrom > 0 && request.YearTo > 0 ? $"{request.YearFrom}–{request.YearTo}" : "no limit")}");
        sb.AppendLine();
        sb.AppendLine("## Information sources and search");
        sb.AppendLine();
        sb.AppendLine($"- Sources: {string.Join(", ", sourceNames)}");
        if (request.ArxivCategories is { Count: > 0 } categories && sourceNames.Contains(SourceCatalog.DisplayNameFor("arxiv")))
            sb.AppendLine($"- arXiv is searched only in the subject categories {ArxivCategories.Natural(categories)} (cat: in its query); the other sources are not limited by subject.");
        sb.AppendLine($"- At most {request.MaxResultsPerSource} record{(request.MaxResultsPerSource == 1 ? "" : "s")} per source; the language model adds up to three extra search strings (recorded below as an amendment).");
        sb.AppendLine($"- Citation chaining (references and citing papers of included studies via OpenAlex): {(request.CitationChaining ? "yes" : "no")}");
        if (RapidProfile.Applies(request))
            sb.AppendLine(RapidLimitsText.Protocol(request));
        if (LivingProfile.Applies(request))
            sb.AppendLine(LivingModeText.Protocol(request, createdUtc));
        if (request.CitationChaining && seedStudies > 0)
            sb.AppendLine($"- Seed studies: the {seedStudies} included studies with the most citations per year since publication, chosen in code from the databases' citation counts, are built out further, keeping the {seedPerDirection} references and the {seedPerDirection} citing works with the most citations per year for each.");
        sb.AppendLine();
        sb.AppendLine("## Selection, extraction and appraisal");
        sb.AppendLine();
        if (RapidProfile.Applies(request))
            sb.AppendLine(TargetedScreeningText.Protocol(model, temperature, runId));
        else sb.AppendLine(request.DualScreening && MethodsSectionWriter.TwoScreeningModels(model, secondScreeningModel)
            ? $"- Screening at {temperature} on title, abstract and metadata, done twice with two independent prompts, first by {model} and then by a second model, {secondScreeningModel!.Trim()}; disagreements are settled by a third reading against the criteria and flagged for human attention."
            : $"- Screening by {model} at {temperature} on title, abstract and metadata{(request.DualScreening ? ", done twice with two independent prompts; disagreements are settled by a third reading against the criteria and flagged for human attention" : "")}.");
        sb.AppendLine($"- Human check of screening decisions before the write-up: {(request.HumanScreeningReview ? $"yes (waits up to {runs.ScreeningReviewTimeoutHours} hours)" : "no")}");
        if (request.BlindScreeningSample)
            sb.AppendLine($"- Blind sample: a person screens {BlindScreeningSample.DrawRule}, without seeing the model's decisions; seed {TargetedSecondScreening.SeedOf(runId)}.");
        if (request.ReframeWhenTooFew)
            sb.AppendLine($"- If screening includes fewer than {TopicReframe.MinIncluded} studies, the run pauses before the write-up and offers reframed search phrases; the person may go on or stop to search again (waits up to {runs.ScreeningReviewTimeoutHours} hours).");
        if (request.ReframesRun is { } earlier)
            sb.AppendLine($"- This run searches again with a reframed query after run {earlier}, which stopped because screening included too few studies; that run's {ReframeFile.FileName} holds the suggestions and the choice.");
        sb.AppendLine("- Data extraction (study type, method, sample, findings, limitations) and quality appraisal with MMAT 2018 for each included study, every item backed by a verified quote.");
        foreach (var f in request.ExtractionFields ?? Array.Empty<ExtractionField>())
            sb.AppendLine($"- Extraction field set by the reviewer: {f.Name}{(f.Description.Length > 0 ? $" ({f.Description})" : "")}{(f.Allowed is { Count: > 0 } a ? $"; values: {string.Join(", ", a)}" : "")}{(f.Question is { Length: > 0 } q ? $"; serves {q}" : "")}.");
        sb.AppendLine("- Citation support check of every cited sentence in the synthesis.");
        string artifactKind = ArtifactKinds.Normalize(request.ArtifactKind);
        sb.AppendLine(artifactKind == ArtifactKinds.None
            ? "- No artifact was requested."
            : $"- Artifact built from the results: {ArtifactKinds.All.First(k => k.Key == artifactKind).Label}{(string.IsNullOrWhiteSpace(request.SynthesisDirective) ? "" : $" (\"{request.SynthesisDirective}\")")}.");
        if (inputFlags is { Count: > 0 })
        {
            sb.AppendLine();
            sb.AppendLine("## Input check");
            sb.AppendLine();
            sb.AppendLine("The query, objective or criteria above contain phrases that read like instructions to a language model. The person running the review saw this warning and started the run anyway:");
            sb.AppendLine();
            foreach (var flag in inputFlags) sb.AppendLine($"- {flag}");
        }
        return sb.ToString();
    }

    private static string GivenOrNone(string? value) => string.IsNullOrWhiteSpace(value) ? "none given" : value;

    public static string Amendment(IReadOnlyList<string> searchStrings, DateTime utc, bool reviewedByReviewer = false, string? query = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine();
        sb.AppendLine($"## Amendment {utc:yyyy-MM-dd HH:mm:ss} UTC: search strings planned");
        sb.AppendLine();
        bool queryFirst = searchStrings.Count > 0 && !string.IsNullOrWhiteSpace(query)
            && string.Equals(searchStrings[0].Trim(), query.Trim(), StringComparison.OrdinalIgnoreCase);
        string extra = queryFirst ? "the extra search strings, listed after the search query," : "the extra search strings";
        sb.AppendLine(reviewedByReviewer
            ? $"The person running the review saw {extra} before the run and approved or edited them."
            : $"T{extra[1..]} were proposed by the language model during the run.");
        sb.AppendLine();
        for (int i = 0; i < searchStrings.Count; i++)
            sb.AppendLine($"- \"{searchStrings[i]}\"{(i == 0 && queryFirst ? " (the search query)" : "")}");
        sb.AppendLine();
        sb.AppendLine("The strings are run in this order. A source stops taking further strings once its cap is filled, so a later string may not be run against every source; the search log in the run ledger lists every search that was made.");
        return sb.ToString();
    }
}
