using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// One version of a review in the gallery: a run whose owner added it, with the figures its card and the versions list
// show. Its files are in the entry's folder under v/{Number}/, so its address (/gallery/{entry}/v/{Number}) stays the
// same while newer versions are added. Numbers are never reused, even after a version is dropped or withdrawn. The
// property names are those of entry.json and must not change. Doi is the DOI a repository (Zenodo, OSF) gave the
// version's deposit, as the maintainer wrote it in entry.json; it is read through GalleryDoi.Normalize, so a value that
// is not a DOI is ignored. OwnerTokenSha256 is the SHA-256 of the edit key of the version's run, with a gallery prefix
// (GalleryFingerprint.OwnerToken).
//
// CitationShares is how the citation check judged the report's citations, from the run's ledger (ReviewStats), as whole
// percentages of the citations checked; entries added before the verdicts were recorded only have the number checked.
// GallerySelfCheck holds the counts of the run's self-check of its paper (Report/PaperSelfCheck.cs, self-check.json). A
// run made before the self-check has none, so the gallery never shows a check the run did not make itself.
public sealed record GalleryVersion
{
    public int Number { get; init; }
    public Guid RunId { get; init; }
    public string Title { get; init; } = "";
    public DateTime CompletedUtc { get; init; }

    public DateTime AddedUtc { get; init; }

    public string ToolVersion { get; init; } = "";
    public int Included { get; init; }
    public int Identified { get; init; }
    public int Themes { get; init; }
    public int References { get; init; }
    public CitationShares Citations { get; init; } = new();
    public List<string> Keywords { get; init; } = new();

    public GallerySelfCheck? SelfCheck { get; init; }

    public string? Doi { get; init; }

    public string OwnerTokenSha256 { get; init; } = "";

    public string ShortRunId => RunId.ToString("N")[..8];

    public static GalleryVersion From(GalleryEntry described, int number, DateTime addedUtc, string ownerToken) => new()
    {
        Number = number,
        RunId = described.RunId,
        Title = described.Title,
        CompletedUtc = described.CompletedUtc,
        AddedUtc = addedUtc,
        ToolVersion = described.ToolVersion,
        Included = described.Included,
        Identified = described.Identified,
        Themes = described.Themes,
        References = described.References,
        Citations = described.Citations,
        Keywords = described.Keywords.ToList(),
        SelfCheck = described.SelfCheck,
        OwnerTokenSha256 = ownerToken,
    };
}

public sealed record CitationShares
{
    public int Checked { get; init; }
    public int Supported { get; init; }
    public int Partly { get; init; }
    public int NotSupported { get; init; }
    public int Unverifiable { get; init; }

    public static CitationShares Of(ReviewStats s) => new()
    {
        Checked = s.CitationsChecked,
        Supported = s.CitationsSupported,
        Partly = s.CitationsPartiallySupported,
        NotSupported = s.CitationsNotSupported,
        Unverifiable = s.CitationsUnverifiable,
    };

    public int Percent(int count) => Checked <= 0 ? 0 : (int)Math.Round(100.0 * count / Checked, MidpointRounding.AwayFromZero);

    public bool HasVerdicts => Supported + Partly + NotSupported + Unverifiable > 0;
}

public sealed record GallerySelfCheck(int Passed, int Notes, int Faults)
{
    private static readonly System.Text.Json.JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    [System.Text.Json.Serialization.JsonIgnore] public string Summary => PaperSelfCheck.SummaryLine(Passed, Notes, Faults);

    public static GallerySelfCheck? Read(string folder)
    {
        string path = System.IO.Path.Join(folder, PaperSelfCheckFile.FileName);
        if (!System.IO.File.Exists(path)) return null;
        try
        {
            var file = System.Text.Json.JsonSerializer.Deserialize<PaperSelfCheckFile>(System.IO.File.ReadAllText(path), ReadOptions);
            return file == null || file.Passed + file.Notes + file.Faults == 0 ? null : new(file.Passed, file.Notes, file.Faults);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or System.IO.IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
