using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AuBtechReviewAgent;

// One review in the gallery (entry.json) and the gallery's settings. An entry holds what the catalogue shows about the
// review, the fingerprint that says which review it is, and its versions. Each version is a copy of one run's report
// files in the entry's folder (v/{n}/), so it outlives the run (which is deleted after Runs:RetentionDays) and is drawn
// by the same page as the run's own report. The entry's own figures are those of the version it describes: the newest
// in entry.json, another one after ForVersion. Every value here comes from the run's files and is shown as text. The
// property names are those of entry.json and must not change.
//
// GalleryOptions is the "Gallery" section of the configuration; a relative folder is resolved against the content root.
// MaxEntries counts every version of every review. HiddenIds are entries an administrator has taken down: they are
// neither listed nor opened, and a new consent cannot bring them back. AddedUtc stays when a newer run of the same
// review adds a version, UpdatedUtc is set only once there are two, and ConsentUtc is when the owner last said yes to
// GalleryText.Consent (null in entries made before it was recorded). LastVersion is the highest number ever given, so a
// number is never used twice. An OwnerTokenSha256 on the entry itself is only in entries made before versions; each
// version keeps its own.
//
// GalleryFingerprint says which review a report is, so a new run of the same review updates its entry instead of adding
// a second one: the same card asking the same questions about the same topic. Case, punctuation and white space are
// folded, so "AI in Schools?" and "ai in  schools" are one review; any other word makes it a different one. The owner
// token kept for withdrawing is never the edit key itself, nor the hash in the run's owner.json. An entry id is 12
// lower-case hex digits, unrelated to the run id, so an id can never name another folder.
public sealed class GalleryOptions
{
    public bool Enabled { get; set; } = true;

    public string Folder { get; set; } = Path.Join("App_Data", "gallery");

    public int MaxEntries { get; set; } = 50;

    public List<string> HiddenIds { get; set; } = new();
}

public sealed record GalleryEntry
{
    public const string FileName = "entry.json";

    public string Id { get; init; } = "";
    public Guid RunId { get; init; }
    public string Module { get; init; } = "";
    public string Card { get; init; } = "";
    public string Title { get; init; } = "";
    public List<string> Questions { get; init; } = new();
    public DateTime CompletedUtc { get; init; }

    public DateTime AddedUtc { get; init; }

    public DateTime? UpdatedUtc { get; init; }

    public DateTime? ConsentUtc { get; init; }

    public string ToolVersion { get; init; } = "";
    public int Included { get; init; }
    public int Identified { get; init; }
    public int Themes { get; init; }
    public int CitationsChecked { get; init; }
    public int References { get; init; }
    public CitationShares Citations { get; init; } = new();
    public List<string> Keywords { get; init; } = new();

    public GallerySelfCheck? SelfCheck { get; init; }

    public string? Doi { get; init; }
    public string Fingerprint { get; init; } = "";

    public string OwnerTokenSha256 { get; init; } = "";

    public List<GalleryVersion> Versions { get; init; } = new();

    public int LastVersion { get; init; }

    public int Version { get; init; }

    public GalleryVersion? Newest => Versions.Count == 0 ? null : Versions.MaxBy(v => v.Number);

    public GalleryVersion? VersionOf(int number) => Versions.FirstOrDefault(v => v.Number == number);

    public GalleryEntry ForVersion(GalleryVersion v) => this with
    {
        RunId = v.RunId,
        Title = v.Title,
        CompletedUtc = v.CompletedUtc,
        ToolVersion = v.ToolVersion,
        Included = v.Included,
        Identified = v.Identified,
        Themes = v.Themes,
        References = v.References,
        Citations = v.Citations,
        CitationsChecked = v.Citations.Checked,
        Keywords = v.Keywords,
        SelfCheck = v.SelfCheck,
        Doi = v.Doi,
        Version = v.Number,
    };

    public string ShortRunId => RunId.ToString("N")[..8];

    public DateTime LastChangedUtc => UpdatedUtc ?? AddedUtc;

    public bool IsValidId => GalleryFingerprint.IsEntryId(Id);
}

public static class GalleryFingerprint
{
    public static string Of(string card, string topic, IEnumerable<string> questions)
    {
        string text = Fold(card) + "\n" + Fold(topic) + "\n" + string.Join("\n", questions.Select(Fold).Where(q => q.Length > 0));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32].ToLowerInvariant();
    }

    public static string Fold(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (char c in ReviewInputGuard.WithoutInvalidCodePoints(text).Normalize(NormalizationForm.FormKC).ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    public static string OwnerToken(string editKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("gallery|" + editKey))).ToLowerInvariant();

    public static string NewEntryId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    public static bool IsEntryId(string? id) =>
        id is { Length: 12 } && id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
