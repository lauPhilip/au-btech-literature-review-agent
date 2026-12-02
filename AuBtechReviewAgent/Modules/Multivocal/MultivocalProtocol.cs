using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

/// <summary>
/// The protocol of a multivocal review (G1): the planning answers in the order of the paper's Fig. 7, written in code
/// (never by the model) before anything is searched. Its SHA-256 is recorded with the plan, so any later change to
/// the protocol can be seen. What the review deliberately does not do (decisions 1, 3 and 5 in
/// docs/roadmap/mlr-todo.md) is stated here too, so a reader does not have to guess.
/// </summary>
public static class MultivocalProtocol
{
    /// <summary>The protocol of a planned run, written before anything is searched.</summary>
    /// <param name="seedStudies">How many of the most-cited included academic sources are built out after screening (0: none).</param>
    /// <param name="seedPerDirection">How many references and citing works are kept per seed.</param>
    /// <param name="screeningModel">The model of the first screening; only used with <paramref name="secondScreenerModel"/>.</param>
    /// <param name="secondScreenerModel">The model of the second screenings (#792); empty, or the first's: both screenings are one model.</param>
    public static string Write(MultivocalPlan plan, Guid runId, DateTime createdUtc, int seedStudies = 0, int seedPerDirection = 0,
        string screeningModel = "", string secondScreenerModel = "")
    {
        var sb = new StringBuilder();
        string kind = plan.UsesFormalPool ? "Multivocal Literature Review" : "Grey Literature Review";
        sb.AppendLine($"# Review protocol: {kind}");
        sb.AppendLine();
        sb.AppendLine($"- Run: {runId}");
        sb.AppendLine($"- Written: {createdUtc:yyyy-MM-dd HH:mm} UTC, before any search");
        sb.AppendLine($"- Review type: {kind}, following {MultivocalGuidelines.Reference}");
        sb.AppendLine($"- Sources reviewed: {(plan.UsesFormalPool ? "formal (academic) and grey literature, kept apart in two pools" : "grey literature only")}");
        sb.AppendLine();

        sb.AppendLine("## 1. Need and audience (G2)");
        sb.AppendLine();
        sb.AppendLine($"- Topic: {plan.Topic}");
        sb.AppendLine($"- Goal: {plan.Goal}");
        sb.AppendLine($"- Intended audience: {Audience(plan.Audience)}");
        sb.AppendLine($"- Existing reviews: {(plan.ExistingReviews.Length > 0 ? plan.ExistingReviews : "none named")}");
        sb.AppendLine();

        sb.AppendLine("## 2. Including grey literature (G3, Table 4)");
        sb.AppendLine();
        for (int i = 0; i < MultivocalGuidelines.IncludeGreyQuestions.Count; i++)
        {
            string answer = plan.IncludeGrey.ElementAtOrDefault(i) switch { true => "Yes", false => "No", null => "Not answered" };
            sb.AppendLine($"{i + 1}. {MultivocalGuidelines.IncludeGreyQuestions[i]} {answer}");
        }
        sb.AppendLine();
        int yes = plan.IncludeGrey.Count(a => a == true);
        sb.AppendLine(yes > 0
            ? $"{yes} of {MultivocalGuidelines.IncludeGreyQuestions.Count} answers are \"yes\", which suggests including grey literature."
            : "No answer is \"yes\": by the guidelines, grey literature is not needed and a systematic review may be enough. The reviewer chose to go ahead with grey literature.");
        sb.AppendLine();

        sb.AppendLine("## 3. Research questions (G4, G5)");
        sb.AppendLine();
        foreach (var (number, q) in plan.Numbered())
        {
            var type = MultivocalGuidelines.FindType(q.Type);
            string indent = q.Parent != null ? "  " : "";
            sb.AppendLine($"{indent}- {number}: {q.Text} (type: {type?.Name ?? "not set"}{(type is { HardForSources: true } ? "; sources may not allow this type to be answered" : "")})");
        }
        sb.AppendLine();

        sb.AppendLine("## 4. Search (G6–G8)");
        sb.AppendLine();
        sb.AppendLine("Kinds of grey literature covered (G6):");
        foreach (var key in plan.GreyTypes)
            sb.AppendLine($"- {MultivocalGuidelines.GreyTypes.First(t => t.Key == key).Label}");
        sb.AppendLine();
        sb.AppendLine("Where grey literature is searched (G7):");
        foreach (var key in plan.GreySearches)
            sb.AppendLine($"- {MultivocalGuidelines.SearchLabel(key)}");
        sb.AppendLine();
        sb.AppendLine("Which chosen search can find each kind (G6, G7):");
        foreach (var line in ReachLines(plan))
            sb.AppendLine($"- {line.Text}");
        sb.AppendLine();
        if (plan.UsesFormalPool)
        {
            sb.AppendLine("Where formal (academic) literature is searched (G7):");
            foreach (var key in plan.FormalDatabases)
                sb.AppendLine($"- {SourceCatalog.DisplayNameFor(key)}");
            if (seedStudies > 0)
                sb.AppendLine($"- Citation chaining from seed studies (OpenAlex): after screening, the {seedStudies} included academic sources with the most citations per year since publication, chosen in code from the databases' citation counts, are built out one round in both directions, keeping the {seedPerDirection} references and the {seedPerDirection} citing works with the most citations per year for each; what they find is screened like any academic source.");
            sb.AppendLine();
        }
        sb.AppendLine("Not done, by design:");
        sb.AppendLine("- No general web search engine is used: none offers a search API that is free and allows its results to be kept, which a traceable review needs, so the searches above take its place.");
        if (!plan.GreyTypes.Contains("talks"))
            sb.AppendLine("- Talks and videos are not covered.");
        else
            sb.AppendLine("- A talk or video counts only when its transcript is published with it; quotes are checked against that transcript.");
        sb.AppendLine("- Practitioners and authors are not contacted for sources; only sources found by the searches are reviewed.");
        sb.AppendLine();
        sb.AppendLine(plan.GreySearchStrings.Count > 0 ? "Search strings for grey literature (G7):" : "Search string for grey literature (G7), the topic:");
        foreach (var text in plan.EffectiveGreySearchStrings)
            sb.AppendLine($"- {text}");
        sb.AppendLine();
        if (plan.UsesFormalPool)
            WriteFormalStrings(sb, plan);
        var rule = MultivocalGuidelines.StoppingRules.First(r => r.Key == plan.StoppingRule);
        // The effort-bounded label already says "the top hits of each search string"; with the number it is said once.
        // Saturation takes each string's hits up to the same number, so the protocol states it as the ledger records it (#486).
        sb.AppendLine(plan.StoppingRule switch
        {
            "effort" => $"Stopping rule (G8): Effort bounded: the top {plan.TopHits} hits of each search string.",
            "saturation" => $"Stopping rule (G8): {rule.Label}; the strings are searched in order, up to the top {plan.TopHits} hits of each.",
            _ => $"Stopping rule (G8): {rule.Label}.",
        });
        sb.AppendLine();

        sb.AppendLine("## 5. Selection and quality (G9–G11)");
        sb.AppendLine();
        sb.AppendLine($"Inclusion criteria (G9): {plan.InclusionCriteria}");
        sb.AppendLine($"Exclusion criteria (G9): {(plan.ExclusionCriteria.Length > 0 ? plan.ExclusionCriteria : "none")}");
        sb.AppendLine();
        sb.AppendLine((plan.UsesFormalPool ? "Formal and grey sources are screened with the same criteria and the same care (G10): each source" : "Every source is screened with the same criteria and the same care (G10): it")+$" is screened once by the language model, following the rapid-review practice of single screening with a verified sample. It is screened a second time, independently and with the steps in a different order, when the first screening includes it, is unsure (low or medium confidence, or no summary to judge by) or finds text that looks like instructions, and when it falls in a random audit sample of {Math.Round(MultivocalSecondScreening.AuditShare * 100)}% of its pool, at least {MultivocalSecondScreening.AuditMinimum} sources, drawn from every source the first screening decided, whatever it decided. The sample is drawn with the seed {(runId == Guid.Empty ? "taken from the run's id" : MultivocalSecondScreening.SeedOf(runId))}: the sources ranked by the SHA-256 of the seed, a bar and their address, lowest first. Cohen's kappa is computed on the audit sample only, for each pool and for both; the agreement of the other second screenings is reported apart, as counts. {ScreeningModels(screeningModel, secondScreenerModel)}A source the two screenings disagree on is kept and flagged for the reviewer. Sources found twice under different addresses (the same title) are screened once. The reviewer looks at the flagged decisions and may confirm or change any decision before the quality is scored; the model's decision stays on file.");
        sb.AppendLine($"Each grey source is scored on the quality checklist of Table 7, out of {MultivocalGuidelines.QualityPointsMax} points; sources scoring below {plan.QualityThreshold} points are excluded (G11). Each item scores 1, 0.5 or 0. The language model answers the items that need reading the source, and every point it gives rests on a quote found in the kept text of the source's page; the date, the impact and the outlet type are decided in code. Impact uses the counts the search returned: {GreyQualityChecklist.ImpactRule}.");
        if (plan.UsesFormalPool)
            sb.AppendLine("Each academic source is appraised as in the systematic review, with the Mixed Methods Appraisal Tool (MMAT, 2018), not with Table 7, and every answer rests on a quote found in its text. Its text is its open-access full text where one is found, and otherwise its abstract; which of the two it rests on is recorded and shown wherever the source is listed or cited. The quality threshold applies to grey sources only, so an appraised academic source is kept whatever its appraisal.");
        sb.AppendLine();
        sb.AppendLine("For an opinion piece, its main claim is recorded word for word with the critical questions for an expert opinion that the guidelines take from Rainer (G13): the writer's expertise, field, assertion and evidence are answered from the page with quotes; the writer's trustworthiness is left to the reviewer, since it cannot be judged reliably, and the claim's consistency with other experts is judged in the synthesis.");
        sb.AppendLine();

        sb.AppendLine("## 6. Systematic map and extraction (G12)");
        sb.AppendLine();
        sb.AppendLine("The language model proposes the attributes of the systematic map from the research questions, with values generalised over the sources that passed the quality check. The reviewer edits the map, every version is kept, and the map is fixed before any source is extracted against it. Every source that passed the quality check is then extracted against the fixed map: each value must rest on a quote found in the kept text of the source's page, and what the page does not state is recorded as not stated. The kind of source, whether it is grey or formal literature, its site, date and quality points, and the research questions it covers are recorded in code.");
        sb.AppendLine();

        sb.AppendLine("## 7. Synthesis (G13)");
        sb.AppendLine();
        sb.AppendLine("Before the synthesis, every extracted value is checked against its own quote: a value whose quote does not say what it claims is left out and listed with the reason. For each research question, the language model groups the extracted findings into themes by qualitative coding, and a second, independent placement of the values is compared with the first (Cohen's kappa); every finding goes into a theme or is listed with the reason it fits none, and tensions between sources are named. Every quote is checked again against the kept page text, never the live page. What each theme rests on (how many sources, their outlet tiers and quality points, grey or formal literature) is counted in code, so a theme that rests on 3rd-tier grey literature only is labelled as such.");
        sb.AppendLine();

        sb.AppendLine("## 8. Keeping the evidence");
        sb.AppendLine();
        sb.AppendLine("The text of each web source is kept on the server for the run's lifetime, so every citation check can be repeated. The run archive holds each source's address, access date, SHA-256 fingerprint, the quoted passages and a Wayback Machine link, not the pages themselves.");
        if (plan.InputFlags.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Input check");
            sb.AppendLine();
            sb.AppendLine("Some of the answers above contain phrases that read like instructions to a language model. The person planning the review saw this warning and started the review anyway:");
            sb.AppendLine();
            foreach (var flag in plan.InputFlags) sb.AppendLine($"- {flag}");
        }
        return sb.ToString();
    }

    /// <summary>
    /// The formal search strings, each marked when the language model proposed it and the reviewer accepted it, and the
    /// model's proposals the reviewer did not use, so a reader can see what the reviewer approved.
    /// </summary>
    private static void WriteFormalStrings(StringBuilder sb, MultivocalPlan plan)
    {
        sb.AppendLine(plan.FormalSearchStrings.Count > 0 ? "Search strings for formal literature, separate from those for grey literature:" : "Search string for formal literature, the topic:");
        foreach (var text in plan.EffectiveFormalSearchStrings)
            sb.AppendLine($"- {text}{(plan.FormalSearchStrings.Count > 0 && plan.WasProposed(text) ? " (proposed by the language model, accepted by the reviewer)" : "")}");
        var unused = plan.FormalStringsProposed.Where(p => !plan.EffectiveFormalSearchStrings.Any(t => t.Equals(p, StringComparison.OrdinalIgnoreCase))).ToList();
        if (plan.FormalStringsProposed.Count > 0)
            sb.AppendLine(unused.Count == 0
                ? "The reviewer saw the language model's proposals before the protocol was written and used all of them."
                : $"The reviewer saw the language model's proposals before the protocol was written and did not use: {string.Join("; ", unused)}.");
        else if (plan.FormalSearchStrings.Count > 0)
            sb.AppendLine("The reviewer wrote these strings without asking the language model for proposals.");
        sb.AppendLine();
    }

    private static string Audience(ReviewAudience? audience) => audience switch
    {
        ReviewAudience.Researchers => "researchers",
        ReviewAudience.Practitioners => "practitioners",
        ReviewAudience.Both => "researchers and practitioners",
        _ => "not set",
    };

    /// <summary>
    /// For each kind of grey literature the plan names, the chosen searches that can find it, or a warning that none
    /// can (#249: a live run named five kinds and searched only GitHub). Shared by the planning form and the protocol.
    /// </summary>
    private static string ScreeningModels(string model, string second) => MethodsSectionWriter.TwoScreeningModels(model, second)
        ? $"The first screening is made by {model.Trim()} and the second by {second.Trim()}, both at temperature 0. " + MethodsSectionWriter.ScreenersSentence(model, second)
        : "Both screenings are the same model at temperature 0, so kappa measures how stable its decisions are, not agreement between two people. ";

    public static IReadOnlyList<(string Text, bool Warning)> ReachLines(MultivocalPlan plan) =>
        GreySourceCatalog.Reach(plan.GreyTypes, plan.GreySearches).Select(r =>
        {
            string label = MultivocalGuidelines.GreyTypes.FirstOrDefault(t => t.Key == r.Kind).Label ?? r.Kind;
            return r.Searches.Count > 0
                ? ($"{label}: {string.Join(", ", r.Searches.Select(MultivocalGuidelines.SearchLabel))}.", false)
                : ($"{label}: none of the chosen searches can find this kind, so the review will likely include none.", true);
        }).ToList();
}
