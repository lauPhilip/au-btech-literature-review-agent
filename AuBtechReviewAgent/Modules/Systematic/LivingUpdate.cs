using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// What a living review update did (decision 0029, step L4), kept in the ledger as LivingUpdate and left out for every
// other run: which run it updates and that run's version, the version it makes, the year its search started from,
// how many found records an earlier version had already screened, and how many screening decisions and included
// studies it carried over. RequestFor makes the request of an update from the previous version's ledger: the same
// question, criteria, sources, years, limits, plan and the exact search strings that version sent, so the search can
// be repeated and nothing new is proposed by the model. The update's own key is the caller's.
public sealed class LivingUpdateRecord
{
    public Guid ParentRunId { get; set; }
    public string ParentVersion { get; set; } = "";
    public string Version { get; set; } = "";
    public int SearchedFromYear { get; set; }
    public int ScreenedEarlier { get; set; }
    public int CarriedRecords { get; set; }
    public int CarriedIncluded { get; set; }
}

public static class LivingUpdate
{
    public static ReviewRequest RequestFor(ReviewState parent, UserApiKeys? keys = null) => new(
        parent.SearchQuery, parent.ReviewObjective, parent.InclusionCriteria, parent.ExclusionCriteria, parent.MaxResultsPerSource,
        PeerReviewOnly: parent.PeerReviewOnlyToggle, SynthesisDirective: parent.SynthesisTargetDirective, UserKeys: keys,
        SelectedSources: parent.SelectedSources.ToList(), YearFrom: parent.YearFrom, YearTo: parent.YearTo == 0 ? 0 : Math.Max(parent.YearTo, DateTime.UtcNow.Year),
        DualScreening: parent.DualScreeningRequested, CitationChaining: parent.CitationChainingRequested, ArtifactKind: parent.ArtifactKind,
        SearchStrings: parent.SearchPerspectives.Skip(1).ToList(), Method: LivingProfile.Key, ResearchQuestions: parent.ResearchQuestions.ToList(),
        ArxivCategories: parent.ArxivCategories.ToList(), Frame: parent.Frame, Living: parent.Living);
}
