using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The screening prompt (ScreenPaperAsync) and the peer-review filter. The prompt is used by the review run and by the
// screening evaluation tool, so both measure the same thing, at temperature 0 so repeated runs give the same decisions.
// The second screener works through the criteria in a different order (exclusion first, then positive evidence for
// inclusion), so the two screenings are not the same prompt twice. With a review subject the screener first checks that
// the record is about the subject of the research questions (#962); the evaluation tool may leave it out. An answer for
// a record without an abstract that still describes one is sent back; if the model keeps doing it, the decision is kept
// and its reason flagged (#132). Raise ScreeningPromptVersion whenever a screening prompt changes, so decisions made with
// an older prompt are never reused; it sits beside the prompt it versions, so both change in one commit, and the
// fingerprint of each screener's fixed text is in the cache key as well. The screening steps and answer format are
// shared with the multivocal review (Garousi et al. G10). A peer-review status the filter cannot learn counts as not
// peer reviewed: the filter is on only when the user asked for it. Both screeners name what the study produces or uses
// and test it against the criterion's key term as the field defines it, and accept no stand-in (KeyTermRule, #1189: in
// benchmark reruns b8722494 and 8a46657a a neural network on graphs counted as a knowledge graph, and a solution or a
// molecule as an algorithm). The quote check does not require the key term itself, because code cannot tell which word
// of a criterion is its key term without risking recall.
public partial class PrismaReviewEngine
{
    public const string ScreeningPromptVersion = "screening-v12";

    public static async Task<ScreeningAnswer> ScreenPaperAsync(IChatCompletionService chatService, AcademicPaper paper, string inclusionCriteria, string exclusionCriteria, bool secondScreener = false,
        string? reviewSubject = null)
    {
        bool noAbstract = string.IsNullOrWhiteSpace(paper.Abstract);
        string prompt = ScreeningPrompt(paper, inclusionCriteria, exclusionCriteria, secondScreener, reviewSubject);
        string? Parts(ScreeningAnswer a) => CriterionParts.Problem(a, inclusionCriteria) ?? SubjectCheck.Problem(a);

        if (!noAbstract)
            return SubjectCheck.Apply(CriterionParts.Apply((await LlmJson.GetAsync<ScreeningAnswer>(chatService, prompt, JsonMode(0.0), a => ScreeningAnswer.Validate(a) ?? Parts(a))).Normalized(), paper, inclusionCriteria));

        try
        {
            return SubjectCheck.Apply(CriterionParts.Apply((await LlmJson.GetAsync<ScreeningAnswer>(chatService, prompt, JsonMode(0.0), a => ScreeningAnswer.ValidateWithoutAbstract(a) ?? Parts(a))).Normalized(), paper, inclusionCriteria));
        }
        catch (LlmOutputException)
        {
            var answer = SubjectCheck.Apply(CriterionParts.Apply((await LlmJson.GetAsync<ScreeningAnswer>(chatService, prompt, JsonMode(0.0), a => ScreeningAnswer.Validate(a) ?? Parts(a))).Normalized(), paper, inclusionCriteria));
            if (ScreeningAnswer.ClaimsAnAbstract(answer.Reasoning) || ScreeningAnswer.ClaimsAnAbstract(answer.BriefSummary))
                answer.Reasoning = AbstractClaimWarning + " " + answer.Reasoning;
            return answer;
        }
    }

    public static string ScreeningPrompt(AcademicPaper paper, string inclusionCriteria, string exclusionCriteria, bool secondScreener, string? reviewSubject = null)
    {
        bool subject = !string.IsNullOrWhiteSpace(reviewSubject);
        string authorList = string.Join(", ", paper.Authors ?? new List<string>());
        bool noAbstract = string.IsNullOrWhiteSpace(paper.Abstract);
        string record = $"""
            - Title: {paper.Title}
            - Authors: {authorList}
            - Date Context: {paper.PublishedDate}
            - Publication/Journal Venue: {paper.JournalSource}
            - Abstract: {(noAbstract ? "(none: this record has no abstract)" : paper.Abstract)}
            """;
        string noAbstractNotice = noAbstract
            ? "\nTHIS RECORD HAS NO ABSTRACT. Judge it on the title and venue only, and do not describe or quote an abstract in the reasoning or the summary.\n"
            : "";

        string procedure = ScreeningProcedure(secondScreener);

        return $$"""
            Evaluate the following academic paper against the provided systematically structured PRISMA parameters.

            CRITERIA DIRECTIVES (from the reviewer):
            - Inclusion Thresholds: {{inclusionCriteria}}
            - Exclusion Thresholds: {{exclusionCriteria}}

            {{PromptSafety.ReviewerInputNotice}}

            {{PromptSafety.DataOnlyNotice}}

            PAPER TARGET DATA:
            {{PromptSafety.Wrap(record, "paper metadata and abstract")}}
            {{noAbstractNotice}}
            {{(subject ? SubjectCheck.Procedure(reviewSubject!.Trim()) : "")}}
            {{procedure}}
            {{CriterionParts.Procedure}}
            {{CriterionParts.AlternativesRule}}
            {{KeyTermRule}}
            (The reference string is built separately from the source metadata - do not write one.)

            {{ScreeningAnswerFormat}}
            {{CriterionParts.AnswerField}}
            {{(subject ? SubjectCheck.AnswerField : "")}}
            """;
    }

    private static readonly Lazy<string>[] ScreeningTemplates = { new(() => TemplateOf(false)), new(() => TemplateOf(true)) };

    public static string ScreeningTemplateSha256(bool secondScreener) => ScreeningTemplates[secondScreener ? 1 : 0].Value;

    public static IEnumerable<string> ScreeningTemplate(bool secondScreener)
    {
        AcademicPaper Paper(string abstractText) => new(PromptTemplate.Slot("id"), PromptTemplate.Slot("title"), abstractText,
            PromptTemplate.Slot("date"), new List<string> { PromptTemplate.Slot("authors") }, PromptTemplate.Slot("venue"));
        string inclusion = PromptTemplate.Slot("inclusion"), exclusion = PromptTemplate.Slot("exclusion"), subject = PromptTemplate.Slot("subject");
        yield return ScreeningPrompt(Paper(PromptTemplate.Slot("abstract")), inclusion, exclusion, secondScreener, subject);
        yield return ScreeningPrompt(Paper(""), inclusion, exclusion, secondScreener, subject);
    }

    private static string TemplateOf(bool secondScreener) => PromptTemplate.Hash(ScreeningTemplate(secondScreener));

    public const string KeyTermRule = """
        KEY TERM CHECK:
        For a part that names a thing, say in the reasoning what the study produces or uses, and test that thing against the part's key term as the field defines it. Do not accept a stand-in that only resembles the term: a knowledge graph is a graph of entities and relations, not a neural network on graphs; an algorithm is an algorithm, heuristic or program, not a solution or a molecule. When the thing is only a stand-in, the part is "no", or "unclear" when the abstract does not say. The quote for a "yes" must show the key term itself.
        """;

    public const string AbstractClaimWarning = "(Warning: this reason mentions an abstract, but the record has none, so that part was not read from the record.)";

    public static string ScreeningProcedure(bool secondScreener) => secondScreener
        ? """
              You are the SECOND, INDEPENDENT screener. Work in this order:
              1. Check each exclusion threshold. If one clearly applies, the decision is Excluded.
              2. Otherwise decide Included only if the record gives positive evidence that it meets the inclusion thresholds.
              3. If the title and abstract are too thin to judge, decide on what is there and set confidence to "low".
              4. If Excluded, name the main reason: "exclusion-matched", "off-topic", "inclusion-not-met" or "too-little-information".
              """
        : """
              TASK:
              1. Determine if it should be Included or Excluded.
              2. Create a brief 1-2 sentence executive summary of the paper.
              3. Say how confident you are: "high", "medium" or "low" (low when the abstract is too thin to judge).
              4. If Excluded, name the main reason: "off-topic" (not about the review's subject), "inclusion-not-met" (on topic but misses an inclusion threshold), "exclusion-matched" (an exclusion threshold applies) or "too-little-information" (the record is too thin to show it qualifies).
              """;

    public const string ScreeningAnswerFormat = """
        Respond ONLY with a valid minified JSON object matching this structure exactly:
        {"decision":"Included or Excluded","reasoning":"Why it meets inclusion or hits exclusion parameters.","briefSummary":"The 1-2 sentence executive summary.","confidence":"high, medium or low","exclusionReason":"only when Excluded: off-topic, inclusion-not-met, exclusion-matched or too-little-information"}
        """;

    private async Task<bool> IsPeerReviewedAsync(IChatCompletionService chatService, string sourceName, AcademicPaper paper)
    {
        if (paper.Id.StartsWith("SCOPUS_ID:") || sourceName.Contains("ScienceDirect", StringComparison.OrdinalIgnoreCase))
            return !string.IsNullOrEmpty(paper.JournalSource) && !paper.JournalSource.Contains("Preprint", StringComparison.OrdinalIgnoreCase);

        if (paper.Id.StartsWith("IEEE_") || sourceName.Contains("IEEE", StringComparison.OrdinalIgnoreCase))
            return true;

        if (paper.Id.Contains("arxiv.org", StringComparison.OrdinalIgnoreCase) || sourceName.Contains("arXiv", StringComparison.OrdinalIgnoreCase))
        {
            string combinedMetadata = $"{paper.Title} {paper.JournalSource} {paper.Abstract}";
            bool hasHintOfPublication = combinedMetadata.Contains("Proceedings of", StringComparison.OrdinalIgnoreCase) ||
                                        combinedMetadata.Contains("Journal of", StringComparison.OrdinalIgnoreCase) ||
                                        combinedMetadata.Contains("Transactions on", StringComparison.OrdinalIgnoreCase) ||
                                        combinedMetadata.Contains("Published in", StringComparison.OrdinalIgnoreCase);
            return hasHintOfPublication && await VerifyPeerReviewStatusViaLLMAsync(chatService, paper);
        }

        return await VerifyPeerReviewStatusViaLLMAsync(chatService, paper);
    }

    private sealed class PeerReviewAnswer
    {
        public bool? IsPeerReviewed { get; set; }
    }

    private async Task<bool> VerifyPeerReviewStatusViaLLMAsync(IChatCompletionService chatService, AcademicPaper paper)
    {
        string record = $"- Title: {paper.Title}\n- Venue/Source: {paper.JournalSource}\n- Metadata Abstract Segment: {paper.Abstract}";
        var prompt = $$"""
            Analyze the following document metadata and determine if it has undergone formal peer review (e.g., published in an academic journal, peer-reviewed conference proceedings, or transactional series) or if it remains an un-reviewed preprint/working paper.

            {{PromptSafety.DataOnlyNotice}}

            Document Context:
            {{PromptSafety.Wrap(record, "document metadata")}}

            Respond ONLY with a valid minified JSON object matching this structure exactly:
            { "isPeerReviewed": true } or { "isPeerReviewed": false }
            """;

        try
        {
            var answer = await LlmJson.GetAsync<PeerReviewAnswer>(chatService, prompt, JsonMode(0.0),
                a => a.IsPeerReviewed == null ? "isPeerReviewed must be true or false." : null);
            return answer.IsPeerReviewed == true;
        }
        catch (Exception ex)
        {
            _log.LogWarning("Peer-review check failed for '{Title}': {Message}", paper.Title, LogText.Sanitize(ex.Message));
            return false;
        }
    }
}
