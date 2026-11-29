using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AuBtechReviewAgent;

/// <summary>
/// manifest.json in every download: the SHA-256 fingerprint and size of every file in the archive, plus the
/// run id, protocol hash and exact app version. Anyone can recompute the fingerprints (sha256sum, or
/// Get-FileHash in PowerShell) and see whether any file was changed after the run. The manifest also carries
/// a fingerprint of itself without that field, so it cannot be edited unnoticed either.
/// </summary>
public static class RunManifest
{
    public record Entry(string Path, long Bytes, string Sha256);

    public static string Build(Guid runId, ReviewState? state, IReadOnlyList<(string Path, byte[] Content)> files) =>
        Build(runId, state?.ProtocolHash, state?.RunSettings?.Model, files);

    /// <summary>The manifest for any kind of review: the run id, its protocol hash and model, and every file's fingerprint.</summary>
    public static string Build(Guid runId, string? protocolHash, string? model, IReadOnlyList<(string Path, byte[] Content)> files) =>
        Build(runId, protocolHash, model, files.Select(f => new Entry(f.Path, f.Content.LongLength, Sha256(f.Content))).ToList());

    /// <summary>The same manifest from fingerprints taken while the files were written (<see cref="RunArchive.Write"/>).</summary>
    public static string Build(Guid runId, string? protocolHash, string? model, IReadOnlyList<Entry> fingerprints)
    {
        var entries = fingerprints.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();

        var body = new Dictionary<string, object?>
        {
            ["RunId"] = runId.ToString(),
            ["ProtocolHash"] = protocolHash,
            ["AppVersion"] = RecordingChatCompletionService.AppVersion,
            ["Model"] = model,
            // EU AI Act Art. 50(2): the archive says in machine-readable form that its report is AI-generated, and by what.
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

    /// <summary>Recomputes every fingerprint against the given files; returns the paths that do not match.</summary>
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

    /// <summary>
    /// True when the manifest's own fingerprint (ManifestSha256) matches the rest of the manifest, so the list
    /// of fingerprints itself was not edited. Older manifests without the field return null.
    /// </summary>
    public static bool? ManifestIsIntact(string manifestJson)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(manifestJson)?.AsObject();
        if (node == null || !node.TryGetPropertyValue("ManifestSha256", out var recorded) || recorded == null) return null;
        node.Remove("ManifestSha256");
        return string.Equals(Sha256(Encoding.UTF8.GetBytes(node.ToJsonString())), recorded.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>One file the manifest lists, and what the check found: "Matches", "Changed" or "Missing".</summary>
    public record ArchiveFileStatus(string Path, string Status);

    /// <summary>What checking a downloaded archive found (see <see cref="CheckArchive"/>).</summary>
    public record ArchiveCheck(
        bool HasManifest, bool? ManifestIntact, int FilesListed, IReadOnlyList<string> Changed, IReadOnlyList<string> Missing,
        IReadOnlyList<string> NotListed, string? RunId, string? CreatedUtc, string? AppVersion, string? Model, string? ProtocolHash,
        IReadOnlyList<ArchiveFileStatus>? Files = null)
    {
        /// <summary>Every listed file is present and unchanged, nothing was added, and the manifest is untouched.</summary>
        public bool Unchanged => HasManifest && ManifestIntact != false && Changed.Count == 0 && Missing.Count == 0 && NotListed.Count == 0;
    }

    /// <summary>Most files and bytes an uploaded archive may unpack to (a "zip bomb" stops here, not in memory).</summary>
    public const int MaxArchiveEntries = 5000;
    public const long MaxUnpackedBytes = 400L * 1024 * 1024;

    /// <summary>
    /// Opens a run archive (.zip) and compares every file with the fingerprint in its manifest.json: changed,
    /// missing and added files are listed separately, and the manifest's own fingerprint is checked too.
    /// Throws InvalidDataException for something that is not a zip, or unpacks to more than the limits.
    /// </summary>
    public static ArchiveCheck CheckArchive(Stream zip, long maxUnpackedBytes = MaxUnpackedBytes)
    {
        using var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > MaxArchiveEntries) throw new InvalidDataException($"The archive has more than {MaxArchiveEntries} files.");
        // Each file is fingerprinted while it is unpacked; only manifest.json itself is kept.
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        byte[]? manifestBytes = null;
        long total = 0;
        var buffer = new byte[81920];
        foreach (var entry in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
        {
            using var source = entry.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var copy = entry.FullName == "manifest.json" ? new MemoryStream() : null;
            int read;
            // Count what is actually unpacked; the sizes in the zip's own directory can be forged.
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > maxUnpackedBytes) throw new InvalidDataException($"The archive unpacks to more than {maxUnpackedBytes / (1024 * 1024)} MB.");
                hash.AppendData(buffer, 0, read);
                copy?.Write(buffer, 0, read);
            }
            files[entry.FullName] = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (copy != null) manifestBytes = copy.ToArray();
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

        // Every listed file in the manifest's order, so a reader sees the whole archive and not only what failed (#245).
        var statuses = listed.Select(f => new ArchiveFileStatus(f.Path,
            !files.TryGetValue(f.Path, out var sha) ? "Missing" : sha == f.Sha ? "Matches" : "Changed")).ToList();
        return new ArchiveCheck(true, ManifestIsIntact(manifest), listed.Count, changed, missing, notListed,
            Str("RunId"), Str("CreatedUtc"), Str("AppVersion"), Str("Model"), Str("ProtocolHash"), statuses);
    }
}

/// <summary>
/// protocol.md: the review plan written before the search starts (query, objective, criteria, sources,
/// limits, screening setup, model). PRISMA 2020 asks where a protocol can be accessed; this is it, with a
/// timestamp and fingerprint that predate every result. The search strings the model adds are appended
/// afterwards as a clearly dated amendment.
/// </summary>
public static class ProtocolWriter
{
    /// <summary>The protocol of one systematic run, from its request and the server's settings, before anything is searched.</summary>
    /// <param name="seedStudies">How many of the most-cited included studies citation chaining builds out further (0: none).</param>
    /// <param name="seedPerDirection">How many references and citing works are kept per seed study.</param>
    /// <param name="secondScreeningModel">The second screening's model (Llm:SecondScreenerModel, #777); named only when it is another model.</param>
    public static string Write(Guid runId, ReviewRequest request, IReadOnlyList<string> sourceNames, string model, RunsOptions runs, DateTime createdUtc,
        IReadOnlyList<string>? inputFlags = null, int seedStudies = 0, int seedPerDirection = 0, string? secondScreeningModel = null)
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
        sb.AppendLine($"- Review objective: {request.Objective}");
        if (request.ResearchQuestions is { Count: > 0 } questions)
            for (int i = 0; i < questions.Count; i++) sb.AppendLine($"- Research question {i + 1} (RQ{i + 1}): {questions[i]}");
        sb.AppendLine();
        sb.AppendLine("## Eligibility");
        sb.AppendLine();
        sb.AppendLine($"- Inclusion: {request.Inclusion}");
        sb.AppendLine($"- Exclusion: {request.Exclusion}");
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
        if (request.CitationChaining && seedStudies > 0)
            sb.AppendLine($"- Seed studies: the {seedStudies} included studies with the most citations per year since publication, chosen in code from the databases' citation counts, are built out further, keeping the {seedPerDirection} references and the {seedPerDirection} citing works with the most citations per year for each.");
        sb.AppendLine();
        sb.AppendLine("## Selection, extraction and appraisal");
        sb.AppendLine();
        sb.AppendLine(request.DualScreening && MethodsSectionWriter.TwoScreeningModels(model, secondScreeningModel)
            ? $"- Screening at temperature 0 on title, abstract and metadata, done twice with two independent prompts, first by {model} and then by a second model, {secondScreeningModel!.Trim()}; disagreements are included and flagged for human attention."
            : $"- Screening by {model} at temperature 0 on title, abstract and metadata{(request.DualScreening ? ", done twice with two independent prompts; disagreements are included and flagged for human attention" : "")}.");
        sb.AppendLine($"- Human check of screening decisions before the write-up: {(request.HumanScreeningReview ? $"yes (waits up to {runs.ScreeningReviewTimeoutHours} hours)" : "no")}");
        sb.AppendLine("- Data extraction (study type, method, sample, findings, limitations) and quality appraisal with MMAT 2018 for each included study, every item backed by a verified quote.");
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

    public static string Amendment(IReadOnlyList<string> searchStrings, DateTime utc, bool reviewedByReviewer = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine();
        sb.AppendLine($"## Amendment {utc:yyyy-MM-dd HH:mm:ss} UTC: search strings planned");
        sb.AppendLine();
        sb.AppendLine(reviewedByReviewer
            ? "The person running the review saw the extra search strings before the run and approved or edited them."
            : "The extra search strings were proposed by the language model during the run.");
        sb.AppendLine();
        foreach (var s in searchStrings) sb.AppendLine($"- \"{s}\"");
        sb.AppendLine();
        // Written before the search, so it cannot say which strings ran; the search log does (issue #562).
        sb.AppendLine("The strings are run in this order. A source stops taking further strings once its cap is filled, so a later string may not be run against every source; the search log in the run ledger lists every search that was made.");
        return sb.ToString();
    }
}
