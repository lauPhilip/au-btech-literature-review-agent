using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// What a living review update did (decision 0029, step L4), kept in the ledger as LivingUpdate and left out for every
// other run: which run it updates and that run's version, the version it makes, the year its search started from,
// how many found records an earlier version had already screened, and how many screening decisions and included
// studies it carried over. RequestFor makes the request of an update from the previous version's ledger: the same
// question, criteria, sources, years, limits, plan and the exact search strings that version sent, so the search can
// be repeated and nothing new is proposed by the model. The update's own key is the caller's, and the request is marked as
// an update, so the plan's rules for a new review do not refuse it near its end date (#1493). Versions have two parts
// (step L5): an update that adds a study, finds one retracted or changes the method is the next major version (2, 3);
// one that does none of these is a quiet update, a minor version (2.1, 2.2) with a short note instead of a paper, and
// its minor part counts the quiet updates in a row, which the plan's retirement rule reads (LivingVersion).
public sealed class LivingUpdateRecord
{
    public Guid ParentRunId { get; set; }
    public string ParentVersion { get; set; } = "";
    public string Version { get; set; } = "";
    public int SearchedFromYear { get; set; }
    public int ScreenedEarlier { get; set; }
    public int CarriedRecords { get; set; }
    public int CarriedIncluded { get; set; }
    public bool Quiet { get; set; }
}

public static class LivingVersion
{
    public static (int Major, int Minor) Parse(string? version)
    {
        var parts = (version ?? "").Split('.');
        int major = int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int m) && m > 0 ? m : 1;
        int minor = parts.Length > 1 && int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : 0;
        return (major, minor);
    }

    public static string Next(string? parent, bool quiet)
    {
        var (major, minor) = Parse(parent);
        return quiet ? $"{major}.{minor + 1}" : (major + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string Major(string? version) => Parse(version).Major.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static int QuietInARow(string? version) => Parse(version).Minor;
}

public static class LivingUpdate
{
    public static ReviewRequest RequestFor(ReviewState parent, UserApiKeys? keys = null) => new(
        parent.SearchQuery, parent.ReviewObjective, parent.InclusionCriteria, parent.ExclusionCriteria, parent.MaxResultsPerSource,
        PeerReviewOnly: parent.PeerReviewOnlyToggle, SynthesisDirective: parent.SynthesisTargetDirective, UserKeys: keys,
        SelectedSources: parent.SelectedSources.ToList(), YearFrom: parent.YearFrom, YearTo: parent.YearTo == 0 ? 0 : Math.Max(parent.YearTo, DateTime.UtcNow.Year),
        DualScreening: parent.DualScreeningRequested, CitationChaining: parent.CitationChainingRequested, ArtifactKind: parent.ArtifactKind,
        SearchStrings: parent.SearchPerspectives.Skip(1).ToList(), Method: LivingProfile.Key, ResearchQuestions: parent.ResearchQuestions.ToList(),
        ArxivCategories: parent.ArxivCategories.ToList(), Frame: parent.Frame, Living: parent.Living, UpdatesEarlierVersion: true);
}
