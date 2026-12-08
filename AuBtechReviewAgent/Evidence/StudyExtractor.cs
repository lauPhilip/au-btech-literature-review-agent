using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

#pragma warning disable SKEXP0070
using Microsoft.SemanticKernel.Connectors.MistralAI;

namespace AuBtechReviewAgent;

// Structured data extraction and quality appraisal per included study, the two PRISMA steps between screening and
// synthesis. For each paper the model reads the abstract and the most relevant passages and fills an extraction form
// (study type, method, sample, key findings, limitations) and the Mixed Methods Appraisal Tool (MMAT, version 2018)
// criteria for the study's category. Every value must come with a verbatim quote, and each quote is checked against the
// text in code; a "yes" or "no" whose quote is not in the paper becomes cant_tell. MMAT is not scored into a single
// number (its authors advise against that). A study with only a title is not sent to the model and is marked not
// appraised (#148). With a full text, extra passages are chosen for the appraisal, since the extraction passages often
// miss data collection and analysis (#149). An answer is checked strictly first; if the model does not fix a problem
// when it is sent back, it is asked once more with the basic checks and the note names the problem left. A systematic
// extraction keeps only findings that are results of the study (FindingCheck, #1196): one that is still background or
// has no verb after the second try is left out, and the note says so. The same prompt to the same model is answered
// from the cache (#430). The fingerprint of the prompt without research questions is part of the multivocal formal
// appraisal's cache key. The reviewer's own fields (#1028, StudyExtractor.Fields.cs) are asked for after the fixed
// form, and a prompt without them is as before.
public static partial class StudyExtractor
{
    public static readonly IReadOnlyDictionary<string, string[]> MmatCriteria = new Dictionary<string, string[]>
    {
        ["qualitative"] = new[]
        {
            "1.1 The qualitative approach is appropriate to answer the research question",
            "1.2 The data collection methods are adequate to address the research question",
            "1.3 The findings are adequately derived from the data",
            "1.4 The interpretation of results is sufficiently substantiated by data",
            "1.5 There is coherence between data sources, collection, analysis and interpretation",
        },
        ["quantitative_randomized"] = new[]
        {
            "2.1 Randomization is appropriately performed",
            "2.2 The groups are comparable at baseline",
            "2.3 There are complete outcome data",
            "2.4 Outcome assessors are blinded to the intervention provided",
            "2.5 Participants adhered to the assigned intervention",
        },
        ["quantitative_nonrandomized"] = new[]
        {
            "3.1 The participants are representative of the target population",
            "3.2 Measurements are appropriate regarding both the outcome and the intervention (or exposure)",
            "3.3 There are complete outcome data",
            "3.4 The confounders are accounted for in the design and analysis",
            "3.5 The intervention was administered (or exposure occurred) as intended",
        },
        ["quantitative_descriptive"] = new[]
        {
            "4.1 The sampling strategy is relevant to address the research question",
            "4.2 The sample is representative of the target population",
            "4.3 The measurements are appropriate",
            "4.4 The risk of nonresponse bias is low",
            "4.5 The statistical analysis is appropriate to answer the research question",
        },
        ["mixed_methods"] = new[]
        {
            "5.1 There is an adequate rationale for using a mixed methods design",
            "5.2 The different components of the study are effectively integrated",
            "5.3 The outputs of the integration of components are adequately interpreted",
            "5.4 Divergences and inconsistencies between components are adequately addressed",
            "5.5 The different components adhere to the quality criteria of each method involved",
        },
    };

    internal class ExtractionAnswer
    {
        public string StudyType { get; set; } = "";
        public EvidencedValue? Method { get; set; }
        public EvidencedValue? Sample { get; set; }
        public List<EvidencedValue>? KeyFindings { get; set; }
        public EvidencedValue? Limitations { get; set; }
        public string AppraisalCategory { get; set; } = "";
        public List<AppraisalAnswer>? Appraisal { get; set; }
        public Dictionary<string, EvidencedValue>? Fields { get; set; }
    }

    public const int AppraisalExcerpts = 6;

    public const string NotAppraised = "not_appraised";
    public const string NoText = "no text";

    public static string Prompt(int referenceNumber, string title, string evidenceText, ExtractionFocus? focus)
    {
        string criteriaList = string.Join("\n", MmatCriteria.Select(kv => $"- {kv.Key}: " + string.Join(" | ", kv.Value)));
        var (questionBlock, findingRule, questionField) = QuestionPrompt(focus);
        var (resultRule, kindField) = ResultPrompt(focus);
        var (fieldRule, fieldsField) = FieldPrompt(focus?.Fields);
        return $$"""
            You are extracting data from one study for a systematic literature review, and appraising its quality with the Mixed Methods Appraisal Tool (MMAT, 2018).

            {{PromptSafety.DataOnlyNotice}}

            STUDY: [{{referenceNumber}}] {{title}}
            {{PromptSafety.Wrap(evidenceText, "paper text: abstract and selected passages")}}{{questionBlock}}

            TASK 1 - EXTRACTION. Fill each field from the text above. Every value must have a verbatim quote (one sentence, max 40 words) copied exactly from the text as one unbroken passage (no "...", no rephrasing). If the text does not say, use value "not reported" and an empty quote.
            - studyType: one short phrase (e.g. "design science artefact with case study", "controlled experiment", "survey", "literature review", "position paper").
            - method, sample: a short value of at most {{ShortValueWords}} words in your own words, e.g. "semi-structured interviews" or "24 engineering students". Never copy the quote into the value; the quote is the proof, the value is the answer.
            - limitations: one short sentence of at most {{SentenceWords}} words.
            - keyFindings: 1 to 3 findings, each one short sentence of at most {{SentenceWords}} words.{{findingRule}}{{resultRule}}
            - Keep every number with its unit and sign as the text gives it (write "40-90%", not "40-90").{{fieldRule}}

            TASK 2 - APPRAISAL. First decide if the study is empirical (it has a research question and collects or analyses data to answer it). If not (e.g. a position paper, a system description without evaluation, or a literature review), set appraisalCategory to "not_empirical" and appraisal to []. Otherwise choose ONE category and answer all five of its criteria, each with its id (e.g. "1.1") and "yes", "no" or "cant_tell". A "yes" or "no" needs a verbatim quote that shows it; use "cant_tell" with an empty quote only when the text above does not show it. When passages from the full text are given, most criteria can be answered from them.
            {{criteriaList}}

            Respond ONLY with a minified JSON object:
            {"studyType":"...","method":{"value":"...","quote":"..."},"sample":{"value":"...","quote":"..."},"keyFindings":[{"value":"...","quote":"..."{{questionField}}{{kindField}}}],"limitations":{"value":"...","quote":"..."}{{fieldsField}},"appraisalCategory":"...","appraisal":[{"id":"3.1","answer":"yes","quote":"..."}]}
            """;
    }

    private static readonly Lazy<string> MmatTemplate = new(() => PromptTemplate.Hash(Prompt(0, PromptTemplate.Slot("title"), PromptTemplate.Slot("text"), null)));

    public static string MmatTemplateSha256 => MmatTemplate.Value;

    public static async Task<StudyExtraction> ExtractAsync(IChatCompletionService chat, ReferencedPaper paper, int excerpts = 8, ExtractionFocus? focus = null)
    {
        var result = new StudyExtraction { ReferenceNumber = paper.ReferenceNumber, PaperId = paper.PaperId, Title = paper.Title,
            EvidenceBasis = paper.HasFullText ? "full text" : "abstract only" };

        if (!paper.HasFullText && string.IsNullOrWhiteSpace(paper.Abstract))
        {
            result.EvidenceBasis = NoText;
            result.Method = new EvidencedValue { Value = "not reported" };
            result.Sample = new EvidencedValue { Value = "not reported" };
            result.Limitations = new EvidencedValue { Value = "not reported" };
            result.AppraisalCategory = NotAppraised;
            result.Note = "Not extracted or appraised: neither an abstract nor a full text was available, so there was no text to quote.";
            return result;
        }

        var terms = TextRelevance.Terms("method methodology approach design sample participants dataset case study experiment evaluation results findings show limitations threats validity");
        var appraisalTerms = TextRelevance.Terms("data collection collected interviews questionnaire survey observation analysis analysed analyzed coding themes randomised randomized control group baseline outcome measured measures response rate integration qualitative quantitative mixed rationale interpretation");
        var chunks = ExtractionChunks(paper.Chunks, terms, focus, excerpts);
        var appraisalChunks = GroundingContextBuilder.SelectChunks(paper.Chunks, appraisalTerms, excerpts + AppraisalExcerpts)
            .Where(c => !chunks.Contains(c)).Take(AppraisalExcerpts).ToList();
        var evidence = new StringBuilder();
        evidence.AppendLine($"Title: {paper.Title}");
        evidence.AppendLine($"Abstract: {(string.IsNullOrWhiteSpace(paper.Abstract) ? "(no abstract available)" : paper.Abstract)}");
        foreach (var c in chunks.Concat(appraisalChunks)) evidence.AppendLine($"[page {c.PageNumber}] {c.Text}");
        string evidenceText = evidence.ToString();
        var canonical = CanonicalText.Of(evidenceText);
        bool checkSections = focus != null && paper.HasFullText;
        CanonicalText? background = checkSections ? CanonicalText.Of(FindingCheck.BackgroundText(paper.Chunks)) : null;
        CanonicalText? summary = checkSections ? CanonicalText.Of(paper.Abstract) : null;
        string? FindingProblem(ExtractionAnswer a) => focus == null ? null : FindingCheck.Problem(a.KeyFindings, background, summary);

        string prompt = Prompt(paper.ReferenceNumber, paper.Title, evidenceText, focus);

        var settings = new MistralAIPromptExecutionSettings { Temperature = 0.0 };
        settings.ExtensionData ??= new Dictionary<string, object>();
        settings.ExtensionData["response_format"] = new { type = "json_object" };

        var cache = focus?.Cache is { Enabled: true } enabled ? enabled : null;
        string cacheKey = ReviewCache.Key(PromptVersion, focus?.Model, prompt);
        if (cache != null && cache.TryGet<StudyExtraction>("extraction", cacheKey, out var cached) && cached is { Error: null })
            return WriteOutAcronyms(Reuse(cached, canonical), paper);

        try
        {
            ExtractionAnswer answer;
            try
            {
                answer = await LlmJson.GetAsync<ExtractionAnswer>(chat, prompt, settings,
                    a => BasicProblem(a) ?? QuestionProblem(a, focus) ?? FieldProblem(a.Fields, focus?.Fields) ?? FindingProblem(a) ?? StrictProblem(a, canonical, paper.HasFullText));
            }
            catch (LlmOutputException)
            {
                answer = await LlmJson.GetAsync<ExtractionAnswer>(chat, prompt, settings, BasicProblem);
                string? left = FindingProblem(answer) ?? FieldProblem(answer.Fields, focus?.Fields) ?? StrictProblem(answer, canonical, paper.HasFullText);
                if (left != null) result.Note = $"Kept after a second try with a problem the model did not fix: {left}";
            }

            result.StudyType = answer.StudyType.Trim();
            result.Method = Verify(answer.Method, canonical);
            result.Sample = Verify(answer.Sample, canonical);
            result.Limitations = Verify(answer.Limitations, canonical);
            var findings = answer.KeyFindings ?? new();
            int dropped = focus == null ? 0 : findings.RemoveAll(f => FindingCheck.ProblemOf(f, background, summary) != null);
            if (dropped > 0) result.Note = $"{result.Note} Left out {dropped} finding(s) that were not a result of the study.".Trim();
            result.KeyFindings = PickFindings(findings, focus).Select(f => Verify(f, canonical)).ToList();
            result.AppraisalCategory = answer.AppraisalCategory;
            result.Fields = VerifyFields(answer.Fields, focus?.Fields, canonical);

            if (MmatCriteria.TryGetValue(answer.AppraisalCategory, out var criteria))
            {
                for (int i = 0; i < criteria.Length; i++)
                {
                    string id = criteria[i].Split(' ')[0];
                    var given = answer.Appraisal?.FirstOrDefault(x => CriterionId(x.Id) == id) ?? answer.Appraisal?.ElementAtOrDefault(i);
                    var a = new AppraisalAnswer { Id = id, Criterion = criteria[i][(id.Length + 1)..], Answer = given == null ? "cant_tell" : NormalAnswer(given.Answer), Quote = given?.Quote ?? "" };
                    a.QuoteVerified = CitationSupportChecker.QuoteOccursIn(a.Quote, canonical);
                    if (a.Answer != "cant_tell" && !a.QuoteVerified) a.Answer = "cant_tell";
                    result.Appraisal.Add(a);
                }
            }
            WriteOutAcronyms(result, paper);
            cache?.Set("extraction", cacheKey, result);
        }
        catch (Exception ex)
        {
            result.Error = $"Extraction failed: {ex.Message}";
        }
        return result;
    }
}
