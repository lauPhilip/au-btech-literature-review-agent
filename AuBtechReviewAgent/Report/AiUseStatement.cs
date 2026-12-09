using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// A ready-made statement on the use of AI for a paper or thesis that uses a TraceableAI review: which model, which
// steps it did, what a person checked, and how well the citations held up. Built only from what the run recorded, so it
// never claims a step that did not happen; the reviewer still edits it for their venue. Besides the methods statement
// it gives a short version for acknowledgements that claims no check by anyone, the tool, model and purpose for
// Elsevier's declaration, and the pointer a publisher's copy uses to send readers to the full statement.
//
// With the reviewer's edits of the report, the statement says how many sentences were edited and how their citations
// were checked again; with the run's artifact, that the model chose its content and code drew it. With the run's call
// log it follows RAISE (RAISE working group; Flemyng et al., 2025): each step with its model and days, who checked
// what, how each step was validated and the known limits, and then the kappa and the missing human check are said once,
// in those sentences. Without these, the statement reads word for word as before.
//
// The language edit (once called the stylistic pass) is described as the model rewriting the named parts into plain
// technical English based on ASD-STE100, a rewrite kept only when it passed LanguageEditor.CheckRewrite and
// PlainEnglish.MaxSentenceWords; it claims no compliance with the standard (#599), and the multivocal paper shares it.
// Source texts that hold phrases aimed at a model (#363, #472) are counted by distinct source: those with a strong
// flag, those whose text was kept, and those with only weak flags (they name prompts or instructions as a subject,
// which a review about language models does all the time); a flag changes no decision, and the statement says so. A
// paper that only lost invisible characters is on file too (#369) but is not counted, and flags from an older run's
// scan are judged again with the current patterns (#478). With no flags the sentences are empty. A run on a provider the
// tool's own benchmarks did not test (RunSettings.UntestedProvider, decision 0024) says so after the first sentence.
public static class AiUseStatement
{
    public static string Methods(ReviewState state, Guid runId, ReportEditLog? edits = null, ReviewArtifact? artifact = null, IReadOnlyList<LlmCallRecord>? calls = null)
    {
        var s = state.Stats;
        var inv = CultureInfo.InvariantCulture;
        string model = string.IsNullOrWhiteSpace(state.RunSettings?.Model) ? "a large language model" : $"the large language model {state.RunSettings!.Model}";
        string? fast = state.RunSettings?.FastModel, second = state.RunSettings?.SecondScreenerModel;
        var others = new List<string>();
        if (!string.IsNullOrWhiteSpace(fast)) others.Add(string.IsNullOrWhiteSpace(second) ? $"{fast} for screening and citation checks" : $"{fast} for the first screening and citation checks");
        if (!string.IsNullOrWhiteSpace(second)) others.Add($"{second} for the second screening");
        if (others.Count > 0) model += $" (and {string.Join(", and ", others)})";
        string version = string.IsNullOrWhiteSpace(state.RunSettings?.AppVersion) ? "" : $" (version {state.RunSettings!.AppVersion.Split('+')[0]})";
        string date = (state.CompletedUtc ?? state.Timestamp).ToString("d MMMM yyyy", inv);

        var text = new StringBuilder();
        text.Append(inv, $"This review was conducted with TraceableAI{version}, an open-source tool that runs PRISMA 2020 systematic reviews with {model}, on {date} (run {runId}). ");
        text.Append(UntestedModel(state));
        text.Append("The review protocol (question, eligibility criteria and sources) was written by the authors and fingerprinted before the search. ");

        var automated = new List<string> { "generating additional search phrasings", "screening titles and abstracts against the eligibility criteria" };
        if (state.CitationChainingRequested) automated.Add("screening the references and citing papers of included studies");
        automated.Add("extracting study data and appraising quality with the Mixed Methods Appraisal Tool");
        automated.Add(state.ThematicSynthesis is { Themes.Count: > 0 } ? "coding findings into themes and drafting the synthesis" : "drafting the synthesis");
        automated.Add("checking each citation against the cited paper");
        text.Append("The model was used for ").Append(JoinList(automated)).Append(". ");
        text.Append(LanguageEdit("abstract and introduction"));
        text.Append(ArtifactSentence(artifact));
        if (state.SeedChaining is { Seeds.Count: > 0 })
            text.Append("The seed studies for citation chaining were chosen in code from the citation counts in the databases' metadata, not by the model. ");

        if (state.TargetedScreening is { } targeted)
            text.Append(TargetedScreeningText.Oversight(targeted, s.ThirdReadings > 0 || s.ScreeningDisagreements == 0));
        else if (state.DualScreeningRequested && s.DualScreened > 0)
        {
            text.Append(s.ScreeningDisagreements > 0 && s.ThirdReadings == 0
                ? "Every record was screened twice by independent prompts; disagreements were kept and flagged"
                : "Every record was screened twice by independent prompts; disagreements were settled by a third reading and flagged");
            text.Append(s.ScreeningKappa is double k && calls == null ? string.Create(inv, $" (Cohen's kappa = {k:0.00}). ") : ". ");
        }
        if (BlindSampleText.Oversight(state.BlindSample) is { } blind)
            text.Append(blind);
        if (state.HumanScreeningReviewRequested && s.HumanReviewed > 0)
            text.Append(inv, $"A human reviewer checked {s.HumanReviewed} screening decisions and changed {s.HumanOverrides} of them. ");
        else if (calls == null && !BlindSampleText.Measured(state.BlindSample))
            text.Append("Screening decisions were not checked by a human reviewer within the tool. ");

        if (s.CitationsChecked > 0)
        {
            text.Append(inv, $"Of {s.CitationsChecked} citations in the generated text, {s.CitationsSupported} were judged supported by the cited paper, ");
            text.Append(inv, $"{s.CitationsPartiallySupported} partly supported and {s.CitationsNotSupported} not supported");
            int other = s.CitationsInsufficientEvidence + s.CitationsUnverifiable;
            text.Append(other > 0 ? string.Create(inv, $", and {other} could not be checked") : "");
            text.Append("; a supporting verdict counted only when its quote was found verbatim in the paper. ");
        }
        var withHits = state.FullTextFlags?.Select(f => f with { Flags = PromptSafety.Current(f.Flags, f.Scan) ?? new() })
            .Where(f => f.Flags.Count > 0).ToList() ?? new();
        int flagged = withHits.Where(f => PromptSafety.AnyStrong(f.Flags)).Select(f => f.PaperId).Distinct().Count();
        int mentioned = withHits.Select(f => f.PaperId).Distinct().Count() - flagged;
        text.Append(FlaggedSources(flagged, s.FullTextRetrieved, "full text", "included study", "included studies", mentioned));
        if (edits?.Sentence() is { Length: > 0 } edited) text.Append(edited).Append(' ');
        if (calls != null)
            text.Append(AiUseSteps.StepSentences(AiUseSteps.From(calls))).Append(AiUseOversight.Humans(state))
                .Append(AiUseOversight.Validation(state)).Append(AiUseOversight.Limits());
        text.Append("The complete record of the run (protocol, search responses, every screening decision and model call, and the citation audit) is available as a fingerprinted archive. ");
        text.Append(PaperDeclarations.Responsibility);
        return text.ToString();
    }

    public static string UntestedModel(ReviewState state) => state.RunSettings?.UntestedProvider is { Length: > 0 } provider
        ? $"The model was reached through the {provider}, which TraceableAI's own benchmark reviews have not tested; they ran on Mistral models, so how well screening, extraction and the citation checks work with this model has not been measured by the tool's makers. "
        : "";

    public const string StepsPointer = " The steps, models, checks and limits are set out in the statement on the use of artificial intelligence in the declarations.";

    public static string Short(ReviewState state) =>
        $"The literature search, screening, data extraction, a first draft of the synthesis and a language edit of the abstract and introduction were carried out with TraceableAI using {Models(state)}; " +
        "every citation was automatically checked against the cited paper. " + PaperDeclarations.Responsibility;

    public static string Used(ReviewState state)
    {
        string version = string.IsNullOrWhiteSpace(state.RunSettings?.AppVersion) ? "" : $" (version {state.RunSettings!.AppVersion.Split('+')[0]})";
        return $"TraceableAI{version}, an open-source review tool, with {Models(state)}";
    }

    public const string Purpose = "generate search phrasings, screen records, extract and appraise study data, draft the synthesis, check each citation against the cited paper and edit the language of the abstract and introduction";

    public static string LanguageEdit(string parts) =>
        $"The {parts} were then given a language edit by the model into plain technical English (based on ASD-STE100). " +
        $"Code kept an edit only when it changed no number, citation, quotation or technical name and left no sentence of more than {PlainEnglish.MaxSentenceWords} words; the text before and after each edit is on file. ";

    public static string ArtifactSentence(ReviewArtifact? artifact)
    {
        if (artifact is not { Error: null }) return "";
        string name = artifact.Kind switch
        {
            ArtifactKinds.ConceptMap => "concept map",
            ArtifactKinds.Flowchart => "flowchart",
            ArtifactKinds.Table => "comparison table",
            ArtifactKinds.Bullets => "bullet list",
            _ => "",
        };
        if (name.Length == 0) return "";
        return artifact.IsDiagram
            ? $"The content of the {name} (its boxes and the labelled links between them) was chosen by the model from the findings and drawn in code; every cited box was checked like a sentence of the report" +
              (ArtifactLinks.MethodsSentence(artifact).Length == 0 ? ". "
                  : ", and every link was checked against the studies that both of its boxes cite; a link none of them states is drawn dashed as the review's own reading. ")
            : $"The content of the {name} was chosen by the model from the findings and laid out in code; every cited entry was checked like a sentence of the report. ";
    }

    private static string Models(ReviewState state)
    {
        string model = string.IsNullOrWhiteSpace(state.RunSettings?.Model) ? "a large language model" : state.RunSettings!.Model;
        var others = new[] { state.RunSettings?.FastModel, state.RunSettings?.SecondScreenerModel }.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!);
        return JoinList(others.Prepend(model).ToList());
    }

    public static string FlaggedSources(int flagged, int kept, string text, string one, string many, int mentioned = 0)
    {
        flagged = Math.Max(flagged, 0);
        mentioned = Math.Max(mentioned, 0);
        if (flagged + mentioned == 0) return "";
        kept = Math.Max(kept, flagged + mentioned);
        string sources = kept == 1 ? one : many;
        if (flagged == 0)
            return string.Create(CultureInfo.InvariantCulture,
                $"The {text} of {mentioned} of {kept} {sources} named prompts or model instructions as a subject, but none held a phrase addressed to a model as an instruction; these mentions are kept in the run's record and changed no decision. ");
        string sentence = string.Create(CultureInfo.InvariantCulture,
            $"The {text} of {flagged} of {kept} {sources} contained phrases addressed to a model as instructions; {(flagged == 1 ? "it was" : "they were")} flagged for the reviewer and changed no decision. ");
        return mentioned == 0 ? sentence : sentence + string.Create(CultureInfo.InvariantCulture,
            $"The {text} of {mentioned} more only named prompts or model instructions as a subject; these mentions are kept in the run's record but were not flagged. ");
    }

    private static string JoinList(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1],
    };
}
