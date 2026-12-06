using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The run folders, for every kind of review: where a run lives, its header, who may change it, the reviewer's notes,
// and deleting it. None of this depends on the module that made the run, so pages and modules use this store instead of
// a review engine. Each run has its own folder, WorkspaceStore/{runId}/, named by the run id as 32 hex digits. The run
// id comes from the URL, but its "N" form cannot contain a separator or "..", and Path.GetFileName with a containment
// check make that explicit, so a folder can never resolve outside the workspace even if the code changes later. Runs
// made before run.json existed are recognised by the ledger every one of them has (they were all systematic reviews).
//
// Edit keys: anyone with a run's link can open it and read the report, but only the browser that started the run can
// delete it, submit its screening review, check a citation again or write notes. When a run starts, the dashboard asks
// for an edit key: 32 random bytes that the browser keeps in its local storage and never shows. The store keeps only
// the key's SHA-256 in owner.json, which is not part of the archive. There is deliberately no way to see, copy or
// restore the key: a key that can be saved can also be shared or leaked, and a lost key only means the run expires on
// its own after Runs:RetentionDays. Runs started before edit keys existed have no owner.json and stay editable by
// anyone with the link until they expire. The example run (Runs:DemoRunId) stays as it is for everyone. A running
// review cannot be changed or deleted. A note is saved, replaced or (with empty text) removed only with the edit key,
// up to MaxNotesPerRun notes of MaxNoteLength characters.
public sealed class RunStore
{
    public const string OwnerFile = "owner.json";
    public const string NotesFile = "reviewer-notes.json";
    public const string ProtocolFile = "protocol.md";

    private const string OlderRunLedger = "transparent-process.json";

    public const int MaxNoteLength = 1000;
    public const int MaxNotesPerRun = 500;

    private static readonly SemaphoreSlim NotesGate = new(1, 1);
    private static ILogger _log => AppLog.For<RunStore>();

    private readonly RunsOptions _options;
    private readonly Func<Guid, bool> _isActive;

    public RunStore(string workspaceRoot, RunsOptions? options = null, Func<Guid, bool>? isActive = null)
    {
        WorkspaceRoot = workspaceRoot;
        _options = options ?? new RunsOptions();
        _isActive = isActive ?? (_ => false);
    }

    public string WorkspaceRoot { get; internal set; }

    public string FolderOf(Guid runId)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(WorkspaceRoot));
        string folder = Path.GetFullPath(Path.Join(root, Path.GetFileName(runId.ToString("N"))));
        if (!folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("A run folder resolved outside the workspace.");
        return folder;
    }

    public bool HasRun(Guid runId)
    {
        string folder = FolderOf(runId);
        return File.Exists(Path.Join(folder, RunHeader.FileName)) || File.Exists(Path.Join(folder, OlderRunLedger));
    }

    public bool IsActive(Guid runId) => _isActive(runId);

    public RunHeader? LoadHeader(Guid runId) => RunHeader.Read(FolderOf(runId), runId);

    public string? ReadProtocol(Guid runId)
    {
        string path = Path.Join(FolderOf(runId), ProtocolFile);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private sealed record OwnerRecord(string EditKeySha256, DateTime CreatedUtc);

    public string ClaimRun(Guid runId)
    {
        string folder = FolderOf(runId);
        string path = Path.Join(folder, OwnerFile);
        if (File.Exists(path)) throw new InvalidOperationException("This run already has an owner.");
        Directory.CreateDirectory(folder);
        string key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        File.WriteAllText(path, JsonSerializer.Serialize(new OwnerRecord(HashKey(key), DateTime.UtcNow)));
        return key;
    }

    public bool CanEdit(Guid runId, string? editKey)
    {
        if (IsDemoRun(runId)) return false;
        string folder = FolderOf(runId);
        string path = Path.Join(folder, OwnerFile);
        if (!File.Exists(path)) return Directory.Exists(folder);
        if (string.IsNullOrWhiteSpace(editKey) || editKey.Length > 100) return false;
        try
        {
            var owner = JsonSerializer.Deserialize<OwnerRecord>(File.ReadAllText(path));
            if (owner == null) return false;
            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(owner.EditKeySha256), Encoding.ASCII.GetBytes(HashKey(editKey)));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _log.LogWarning("Run {RunId}: owner record unreadable: {Message}", runId, ex.Message);
            return false;
        }
    }

    public bool HasOwner(Guid runId) => File.Exists(Path.Join(FolderOf(runId), OwnerFile));

    public Guid? DemoRunId =>
        Guid.TryParse(_options.DemoRunId, out var id) && id != Guid.Empty && HasRun(id) ? id : null;

    public bool IsDemoRun(Guid runId) => Guid.TryParse(_options.DemoRunId, out var id) && id == runId;

    private static string HashKey(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();

    public IReadOnlyList<ReviewerNote> LoadNotes(Guid runId)
    {
        string path = Path.Join(FolderOf(runId), NotesFile);
        if (!File.Exists(path)) return Array.Empty<ReviewerNote>();
        try { return JsonSerializer.Deserialize<List<ReviewerNote>>(File.ReadAllText(path)) ?? new(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _log.LogWarning("Run {RunId}: reviewer notes unreadable: {Message}", runId, ex.Message);
            return Array.Empty<ReviewerNote>();
        }
    }

    public async Task<bool> SaveNoteAsync(Guid runId, string? editKey, string kind, int reference, string text, string field = "", int sentenceIndex = -1)
    {
        if (kind is not (ReviewerNote.Citation or ReviewerNote.Study) || reference < 1) return false;
        if (IsActive(runId) || !CanEdit(runId, editKey) || !HasRun(runId)) return false;

        string clean = ReviewInputGuard.Normalize(text, singleLine: false);
        if (clean.Length > MaxNoteLength) clean = clean[..MaxNoteLength];
        if (kind == ReviewerNote.Study) { field = ""; sentenceIndex = -1; }

        await NotesGate.WaitAsync();
        try
        {
            var notes = LoadNotes(runId).Where(n => !n.IsFor(kind, reference, field, sentenceIndex)).ToList();
            if (clean.Length > 0)
            {
                if (notes.Count >= MaxNotesPerRun) return false;
                notes.Add(new ReviewerNote(kind, reference, field, sentenceIndex, clean, DateTime.UtcNow));
            }
            var ordered = notes.OrderBy(n => n.Kind, StringComparer.Ordinal).ThenBy(n => n.Reference)
                .ThenBy(n => n.Field, StringComparer.Ordinal).ThenBy(n => n.SentenceIndex).ToList();
            await SafeFile.WriteAllTextAsync(Path.Join(FolderOf(runId), NotesFile),
                JsonSerializer.Serialize(ordered, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        finally
        {
            NotesGate.Release();
        }
    }

    public bool DeleteRun(Guid runId, string? editKey = null)
    {
        if (IsActive(runId) || !CanEdit(runId, editKey)) return false;
        string folder = FolderOf(runId);
        if (!Directory.Exists(folder)) return false;
        try
        {
            Directory.Delete(folder, recursive: true);
            _log.LogInformation("Run {RunId} deleted by its user.", runId);
            return true;
        }
        catch (Exception ex)
        {
            _log.LogWarning("Run {RunId} could not be deleted: {Message}", runId, ex.Message);
            return false;
        }
    }
}
