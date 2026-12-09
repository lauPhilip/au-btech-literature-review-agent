using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The parent of a living review update (decision 0029, step L3): the previous version's archive, which the owner
// brings back because run folders are deleted after 7 days. The archive is the one input of an update that a user
// controls, so it is checked before anything is read from it, and refused before any model call (decision 0007 gives
// the run back). Check needs every file to match its manifest and the manifest to match itself, as /verify does; the
// manifest's own SHA-256 to be one this site listed for that run (LivingVersionStore), because a manifest is hashed but
// not signed; run.json to name the systematic module and the living card; the ledger to be a living review's with its
// plan; and living-chain.json, when there is one, to be well formed. Every file is parsed as data, never followed.
// Seed unpacks the accepted archive into the new run's parent/ folder, refusing any entry whose path leaves it, and
// writes the new run's living-chain.json: the parent's chain with the parent added. The parent's version is the one its
// ledger gives itself (1 for the first version), so a minor version such as 2.1 keeps its number in the chain.
// ReadLedger and ReadTitle give the unpacked parent's ledger and paper title to the paper and its page, as data.
public sealed record LivingParentCheck(IReadOnlyList<string> Problems, Guid RunId, string ManifestSha256, ReviewState? Ledger, LivingChain Chain, DateTime StartedUtc = default)
{
    public bool Accepted => Problems.Count == 0 && Ledger != null;

    public string Version => Ledger?.LivingUpdate?.Version is { Length: > 0 } version ? version : "1";
}

public static class LivingParent
{
    public const string Folder = "parent";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static LivingParentCheck Check(Stream zip, LivingVersionStore versions)
    {
        var problems = new List<string>();
        var refused = new LivingParentCheck(problems, Guid.Empty, "", null, LivingChain.Empty);
        RunManifest.ArchiveCheck check;
        try
        {
            check = RunManifest.CheckArchive(zip);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            problems.Add("The file is not an archive this site can read.");
            return refused;
        }
        if (!check.HasManifest)
        {
            problems.Add("The archive has no manifest.json, so it cannot be checked.");
            return refused;
        }
        if (!check.Unchanged || check.ManifestIntact != true)
            problems.Add("The archive was changed after it was made, so it cannot be the start of an update.");

        zip.Position = 0;
        var files = Read(zip, "manifest.json", RunHeader.FileName, RunManifest.LedgerFile, LivingChain.FileName);
        string manifestSha = RunManifest.SelfSha256(files["manifest.json"] ?? "") ?? "";
        Guid runId = Guid.TryParse(check.RunId, out var id) ? id : Guid.Empty;
        if (problems.Count == 0 && !versions.Knows(runId, manifestSha))
            problems.Add("This site did not make this archive as a living review, so it cannot be its next version.");

        var header = Parse<RunHeader>(files[RunHeader.FileName]);
        if (header?.Module != ReviewMethod.SystematicKey || !LivingProfile.IsLiving(header.Card) || header.RunId != runId)
            problems.Add("The archive is not a living review.");
        var ledger = Parse<ReviewState>(files[RunManifest.LedgerFile]);
        if (ledger == null || !LivingProfile.IsLiving(ledger.Method) || ledger.Living == null)
            problems.Add("The archive's ledger is not a living review's.");

        var chain = files[LivingChain.FileName] is { } chainJson ? LivingChain.Parse(chainJson) : LivingChain.Empty;
        if (chain == null || chain.Versions.Any(v => v.RunId == runId))
            problems.Add("The archive's list of earlier versions cannot be read.");

        return new LivingParentCheck(problems, runId, manifestSha, problems.Count == 0 ? ledger : null, chain ?? LivingChain.Empty, header?.StartedUtc ?? default);
    }

    public static async Task<int> SeedAsync(Stream zip, LivingParentCheck parent, string runFolder)
    {
        if (!parent.Accepted) throw new InvalidOperationException("Only an accepted parent seeds an update.");
        string target = Path.GetFullPath(Path.Join(runFolder, Folder));
        int count = 0;
        zip.Position = 0;
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true))
        {
            foreach (var entry in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
            {
                string path = Path.GetFullPath(Path.Join(target, entry.FullName));
                if (!path.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                entry.ExtractToFile(path, overwrite: true);
                count++;
            }
        }
        var chain = parent.Chain.Then(new LivingLink(parent.RunId, parent.Version, parent.StartedUtc, parent.ManifestSha256));
        await SafeFile.WriteAllTextAsync(Path.Join(runFolder, LivingChain.FileName), chain.ToJson());
        return count;
    }

    public static ReviewState? ReadLedger(string runFolder) => ReadText(Path.Join(runFolder, Folder, RunManifest.LedgerFile)) is { } json ? Parse<ReviewState>(json) : null;

    public static string? ReadTitle(string runFolder) =>
        ReadText(Path.Join(runFolder, Folder, "prisma-report.json")) is { } json && Parse<PrismaReport>(json)?.TitleItem is { Length: > 0 } title ? title : null;

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static Dictionary<string, string?> Read(Stream zip, params string[] names)
    {
        var found = names.ToDictionary(n => n, _ => (string?)null, StringComparer.Ordinal);
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        foreach (string name in names)
        {
            if (archive.GetEntry(name) is not { } entry) continue;
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            found[name] = reader.ReadToEnd();
        }
        return found;
    }

    private static T? Parse<T>(string? json) where T : class
    {
        if (json == null) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
