using Microsoft.AspNetCore.Components;

namespace AuBtechReviewAgent.Components.Pages;

// The review form: previewing search strings, the year range, the blocker that keeps Start from running, and moving
// focus to a field with a problem. A preview is a model call: the page's own allowance of previews starts again with a
// reload, the limit per address does not. "Start review" is never silently disabled: why the review cannot start yet is
// shown next to the button, not after a click, and pressing it takes you to the field that can fix it (there is none
// for the quota). The composer and the criteria panel report every change, so the page re-checks what is missing and
// saves the draft. The input guard names fields by label, and FieldsByName says where each one lives in the form.
// Advanced options open by themselves when the arXiv categories, the extraction fields or a rapid review's records per
// database or citation chaining, which live there, have a problem. A rapid review needs two databases before it can start
// (RapidProfile), and its other fixed rules come back from the input guard as errors that name their field.
//
// The worked example fills the form so a first-time visitor sees what good input looks like. The exclusion criterion is
// optional, so an empty one reads "None"; a run from before the criteria were stored (no inclusion criterion either)
// points to the protocol, as the Include row does (issue #152).
public partial class Home
{
    [Inject] private AuBtechReviewAgent.ActionLimiter Actions { get; set; } = default!;

    internal async Task PreviewSearchStrings()
    {
        if (previewingStrings || previewsLeft <= 0 || string.IsNullOrWhiteSpace(searchQuery)) return;
        if (!Actions.TryTake(AuBtechReviewAgent.ActionLimiter.ProposeStrings, clientAddress, out string limited))
        {
            previewError = limited;
            return;
        }
        previewingStrings = true;
        previewError = null;
        previewsLeft--;
        try
        {
            var strings = await ReviewEngine.PreviewSearchStringsAsync(searchQuery, reviewObjective, inclusionCriteria, sessionKeys);
            reviewedSearchStrings = strings.Take(AuBtechReviewAgent.ReviewInputGuard.MaxSearchStrings).ToList();
            previewQuery = searchQuery.Trim();
            if (reviewedSearchStrings.Count == 0)
                previewError = "The model did not propose other phrasings. Add your own, or let the model try again during the run.";
        }
        catch (Exception ex)
        {
            Logger.LogInformation("Search-string preview failed: {Error}", ex.GetType().Name);
            previewError = "The preview did not work just now. The model will propose the search strings during the run instead.";
        }
        finally
        {
            previewingStrings = false;
        }
    }

    internal async Task ConfirmFlaggedInput()
    {
        confirmedFlagSignature = pendingFlagSignature;
        await StartReviewProcess();
    }
    internal void RefreshQuotaAndSources()
    {
        quotaStatus = Quota.GetStatus(clientAddress, currentTier);
        sourceAvailability = ReviewEngine.GetSourceAvailability(runKeys);
        if (maxResults > maxResultsCeiling) maxResults = maxResultsCeiling;
    }

    internal List<string> SelectedAvailableSources() =>
        State.SelectedSources.Where(k => sourceAvailability.TryGetValue(k, out var ok) && ok).ToList();

    internal void SetYears(int from)
    {
        yearFrom = from;
        yearTo = DateTime.UtcNow.Year;
    }

    internal string? StartBlocker()
    {
        if (!quotaStatus.Allowed) return string.IsNullOrWhiteSpace(quotaStatus.Message) ? "No runs left for now." : quotaStatus.Message;
        if (string.IsNullOrWhiteSpace(searchQuery)) return "Add a search query.";
        if (string.IsNullOrWhiteSpace(inclusionCriteria)) return "Say which studies to include, under Criteria.";
        if (SelectedAvailableSources().Count == 0) return "Select at least one database, under Criteria.";
        if (IsRapid && SelectedAvailableSources().Count < AuBtechReviewAgent.RapidProfile.MinSources) return "A rapid review searches at least two databases. Select another, under Criteria.";
        if (IsRapid && string.IsNullOrWhiteSpace(yearReason)) return "Say why a rapid review searches only these years, under Criteria.";
        return null;
    }

    internal string? BlockerTarget()
    {
        if (!quotaStatus.Allowed) return null;
        if (string.IsNullOrWhiteSpace(searchQuery)) return "f-query";
        if (string.IsNullOrWhiteSpace(inclusionCriteria)) return "f-inclusion";
        if (SelectedAvailableSources().Count == 0) return "f-sources";
        if (IsRapid && SelectedAvailableSources().Count < AuBtechReviewAgent.RapidProfile.MinSources) return "f-sources";
        if (IsRapid && string.IsNullOrWhiteSpace(yearReason)) return "f-year-reason";
        return null;
    }

    internal void FocusField(string fieldId)
    {
        if (CriteriaFields.Contains(fieldId)) criteriaOpen = true;
        pendingFocus = fieldId;
    }

    internal void GoToProblem()
    {
        if (BlockerTarget() is { } fieldId) FocusField(fieldId);
    }

    internal void FormChanged() { }

    internal async Task StartOrShowProblem()
    {
        if (StartBlocker() != null)
        {
            GoToProblem();
            return;
        }
        await StartReviewProcess();
    }

    internal static readonly (string Name, string FieldId)[] FieldsByName =
    {
        ("Search query", "f-query"), ("Review objective", "f-objective"), ("Research question", "f-questions"),
        ("Inclusion criteria", "f-inclusion"), ("Exclusion criteria", "f-exclusion"), ("Artifact target", "f-directive"),
        (AuBtechReviewAgent.Components.Dashboard.ArxivCategoriesField.ErrorPrefix, "f-arxiv-categories"),
        ("Databases", "f-sources"), ("Records per database", "f-max"), ("Why these years", "f-year-reason"),
        ("Update every", "f-living-cadence"), ("End date", "f-living-end"), ("Quiet updates", "f-living-quiet"),
    };

    internal void FocusFirstInvalidField()
    {
        if (inputCheck is not { IsValid: false }) return;
        foreach (var error in inputCheck.Errors)
        {
            var field = FieldsByName.FirstOrDefault(f => error.StartsWith(f.Name, StringComparison.Ordinal));
            if (field.FieldId != null)
            {
                FocusField(field.FieldId);
                return;
            }
        }
    }

    internal bool AdvancedForced() =>
        AuBtechReviewAgent.Components.Dashboard.FieldHelp.Invalid(inputCheck, AuBtechReviewAgent.Components.Dashboard.ArxivCategoriesField.ErrorPrefix) != null
        || AuBtechReviewAgent.Components.Dashboard.FieldHelp.Invalid(inputCheck, AuBtechReviewAgent.Components.Dashboard.ExtractionFieldsField.ErrorPrefix) != null
        || AuBtechReviewAgent.Components.Dashboard.FieldHelp.Invalid(inputCheck, "Records per database") != null
        || AuBtechReviewAgent.Components.Dashboard.FieldHelp.Invalid(inputCheck, "Citation chaining") != null;

    internal string AdvancedSummary()
    {
        var on = new List<string>();
        if (State.DualScreening) on.Add("dual screening");
        if (State.CitationChaining) on.Add("chaining");
        if (State.ReviewScreeningFirst) on.Add("your check");
        if (requirePeerReview) on.Add("peer-reviewed");
        var arxiv = AuBtechReviewAgent.ArxivCategories.Normalize(ArxivCategoriesSent());
        if (arxiv.Count > 0) on.Add("arXiv: " + string.Join(", ", arxiv));
        int fields = AuBtechReviewAgent.StudyExtractor.FieldLines(State.ExtractionFields).Count;
        if (fields > 0) on.Add(fields == 1 ? "1 extraction field" : $"{fields} extraction fields");
        return on.Count == 0 ? $"{maxResults} per source" : $"{string.Join(", ", on)} · {maxResults} per source";
    }

    internal void LoadExample()
    {
        searchQuery = "agentic AI software frameworks";
        reviewObjective = "Which safety and fault-tolerance mechanisms do agentic AI frameworks use, and how are they evaluated?";
        researchQuestionsText = "Which safety and fault-tolerance mechanisms do agentic AI frameworks use?\nHow are these mechanisms evaluated, and with what evidence?";
        inclusionCriteria = "Studies that describe or evaluate an agent framework or orchestration loop, with some form of evaluation.";
        exclusionCriteria = "Studies about agriculture or marketing; opinion pieces without evidence.";
        SetYears(2020);
        prefillNotice = "An example review was filled in. Change anything you like, or start it as it is.";
    }

    internal string ExclusionShown() =>
        runInfo == null ? (string.IsNullOrWhiteSpace(exclusionCriteria) ? "None" : exclusionCriteria)
        : !string.IsNullOrWhiteSpace(runInfo.ExclusionCriteria) ? runInfo.ExclusionCriteria
        : string.IsNullOrWhiteSpace(runInfo.InclusionCriteria) ? "(see the protocol)" : "None";
}
