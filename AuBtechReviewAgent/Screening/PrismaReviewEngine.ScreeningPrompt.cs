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
// and its reason flagged (#132). A third reading (ThirdReading, #1138) is the first prompt with its block added at the end, so the fingerprints
// are unchanged. Raise ScreeningPromptVersion whenever a screening prompt changes, so decisions made with
// an older prompt are never reused; it sits beside the prompt it versions, so both change in one commit, and the
// fingerprint of each screener's fixed text is in the cache key as well. The screening steps and answer format are
// shared with the multivocal review (Garousi et al. G10). The peer-review filter reads the record's metadata first
// (PublicationCheck, #1298) and asks the model only when the metadata does not say. A peer-review status the filter
// cannot learn counts as not peer reviewed: the filter is on only when the user asked for it. screening-v14 changes no
// prompt text: the cache keeps an answer after the checks in code, so the outcome check of #1297 needed a new version,
// or the Tasarsu rerun on 528e935 reused 11 answers whose outcome parts the old key-term check had turned unclear.
// screening-v15 says in the key-term rule that a learned agent or the plan it outputs is not an algorithm (#1359).
// Since screening-v16 the cache keeps the model's answer as read (ReadPaperAsync), before the checks in code, and
// CheckAnswer runs the checks on every use, cached or new, on a copy, so a change to a check reaches cached answers
// without a new version (#1355). Entries of v15 and earlier hold answers already checked, so v16 leaves them unused.
public partial class PrismaReviewEngine
{
    public const string ScreeningPromptVersion = "screening-v16";

    public static async Task<ScreeningAnswer> ScreenPaperAsync(IChatCompletionService chatService, AcademicPaper paper, string inclusionCriteria, string exclusionCriteria, bool secondScreener = false,
        string? reviewSubject = null, string? thirdReading = null) =>
        CheckAnswer(await ReadPaperAsync(chatService, paper, inclusionCriteria, exclusionCriteria, secondScreener, reviewSubject, thirdReading), paper, inclusionCriteria);

    public static ScreeningAnswer CheckAnswer(ScreeningAnswer read, AcademicPaper paper, string inclusionCriteria) =>
        SubjectCheck.Apply(CriterionParts.Apply(Copy(read).Normalized(), paper, inclusionCriteria));

    public static async Task<ScreeningAnswer> ReadPaperAsync(IChatCompletionService chatService, AcademicPaper paper, string inclusionCriteria, string exclusionCriteria, bool secondScreener = false,
        string? reviewSubject = null, string? thirdReading = null)
    {
        bool noAbstract = string.IsNullOrWhiteSpace(paper.Abstract);
        string prompt = ScreeningPrompt(paper, inclusionCriteria, exclusionCriteria, secondScreener, reviewSubject);
        if (thirdReading != null) prompt = $"{prompt}\n\n{thirdReading}";
        string? Parts(ScreeningAnswer a) => CriterionParts.Problem(a, inclusionCriteria) ?? SubjectCheck.Problem(a);

        if (!noAbstract)
            return (await LlmJson.GetAsync<ScreeningAnswer>(chatService, prompt, JsonMode(0.0), a => ScreeningAnswer.Validate(a) ?? Parts(a))).Normalized();

        try
        {
            return (await LlmJson.GetAsync<ScreeningAnswer>(chatService, prompt, JsonMode(0.0), a => ScreeningAnswer.ValidateWithoutAbstract(a) ?? Parts(a))).Normalized();
        }
        catch (LlmOutputException)
        {
            var answer = (await LlmJson.GetAsync<ScreeningAnswer>(chatService, prompt, JsonMode(0.0), a => ScreeningAnswer.Validate(a) ?? Parts(a))).Normalized();
            if (ScreeningAnswer.ClaimsAnAbstract(answer.Reasoning) || ScreeningAnswer.ClaimsAnAbstract(answer.BriefSummary))
                answer.Reasoning = AbstractClaimWarning + " " + answer.Reasoning;
            return answer;
        }
    }

    private static ScreeningAnswer Copy(ScreeningAnswer a) =>
        System.Text.Json.JsonSerializer.Deserialize<ScreeningAnswer>(System.Text.Json.JsonSerializer.Serialize(a))!;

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
            {{CriterionParts.KeyTermRule}}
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

    private async Task<bool> IsPeerReviewedAsync(IChatCompletionService chatService, string sourceName, AcademicPaper paper) =>
        PublicationCheck.PeerReviewed(paper, sourceName) ?? await VerifyPeerReviewStatusViaLLMAsync(chatService, paper);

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
