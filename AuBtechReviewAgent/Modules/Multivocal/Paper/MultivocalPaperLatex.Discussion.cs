using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The discussion of a multivocal paper (#460, #461): each research question with its answer in one place (the model's,
// checked with the discussion, or the one written in code), the discussion that builds on them, the parts after it and
// the conclusion, in the order the page and main.tex show them; a part that could not be written is said in code and
// left out. A question answered in code is shown once in the results, by its answer in code, even when the paper file
// holds theme sections for it; a paper written before #458 answered a relationship question with themes that grouped
// every outcome, and its answer is now the pairing in code.
//
// The limitations of how the review was done are written in code (#460): what the model did, what the grey sources are,
// and what the academic sources were read from. The writing prompts say this is written separately, so the model's
// limitations of the evidence leave it out. It is headed "Threats to validity", as in Garousi et al.'s own reviews.
// The benefits of the review (G14 of Garousi et al. 2019 asks for one, beside the implications) are written in code
// too, from the run's counts and the plan's audience. The statement on the use of AI names only the parts the
// model actually wrote in this paper.
public static partial class MultivocalPaper
{
    public static List<PaperSection> DiscussionParts(MultivocalReportInput input, MultivocalPaperFile paper, MultivocalCitationAudit? audit)
    {
        var parts = new List<PaperSection>();
        if (paper.Answers.Count > 0) parts.Add(AnswersSection(paper));
        parts.Add(new PaperSection("Interpretation", string.IsNullOrWhiteSpace(paper.Discussion) ? MultivocalWriter.DiscussionUnwrittenText : paper.Discussion));
        void Part(string heading, string text) { if (!string.IsNullOrWhiteSpace(text)) parts.Add(new PaperSection(heading, text)); }
        Part(LimitationsHeading, paper.Limitations);
        parts.Add(new PaperSection(ReviewLimitationsHeading, ReviewLimitations(input)));
        Part(ImplicationsHeading, paper.Implications);
        Part(FutureResearchHeading, paper.FutureResearch);
        parts.Add(new PaperSection(BenefitsHeading, Benefits(input, audit)));
        if (audit?.SupportSummary != null) parts.Add(new PaperSection("Automated citation check", CheckNote(audit)));
        return parts;
    }

    public const string AnswersHeading = "Answers to the research questions";
    public const string LimitationsHeading = "Limitations of the evidence";
    public const string ReviewLimitationsHeading = "Threats to validity";
    public const string ImplicationsHeading = "Implications for practitioners";
    public const string FutureResearchHeading = "Implications for researchers";
    public const string BenefitsHeading = "Benefits of this review";

    public static string Benefits(MultivocalReportInput input, MultivocalCitationAudit? audit)
    {
        var plan = input.Planned.Plan;
        var flow = MultivocalPaperParts.Flow(input);
        int questions = plan.Numbered().Count;
        string reader = plan.Audience == null ? "This review" : $"For {MultivocalReporter.Audience(plan.Audience)}, this review";
        string sources = flow.Extracted == 1 ? "1 source says" : $"{flow.Extracted} sources say";
        string themes = flow.Themes == 1 ? "1 theme" : $"{flow.Themes} themes";
        string answers = questions == 1 ? "an answer to its research question" : $"an answer to each of its {questions} research questions";
        string check = audit?.SupportSummary != null ? ", and each citation was checked against that text" : "";
        return $"{reader} gathers in one place what {sources} on its topic, in {themes}, with {answers}. " +
               $"Every finding rests on a quote found in the kept text of its source{check}, so a reader can trace each claim to where it came from. " +
               "The source repository lists every source with its outlet tier and quality score, and the run archive holds every decision, so the review can be repeated, extended, or used as the starting pool of a new one.";
    }

    public static PaperSection AnswersSection(MultivocalPaperFile paper)
    {
        var text = new StringBuilder();
        var latex = new StringBuilder();
        foreach (var a in paper.Answers)
        {
            text.Append($"{a.Question}. {a.QuestionText} {a.Text}\n\n");
            latex.AppendLine($@"\noindent\textbf{{{PaperLatex.Escape(a.Question)}. {PaperLatex.Escape(a.QuestionText)}}} {MultivocalPaperParts.Prose(a.Text)}\par\smallskip");
        }
        return new PaperSection(AnswersHeading, text.ToString().Trim(), latex.ToString());
    }

    public static List<PaperResult> ShownResults(MultivocalReportInput input, MultivocalPaperFile paper)
    {
        var questions = input.Planned.Plan.Numbered().ToDictionary(q => q.Number, q => q.Question);
        var shown = new List<PaperResult>();
        foreach (var r in paper.Results)
        {
            if (!questions.TryGetValue(r.Question, out var q) || !MultivocalPaperParts.AnsweredInCode(q.Type)) { shown.Add(r); continue; }
            if (shown.Any(s => s.Question == r.Question)) continue;
            shown.Add(r.Kind == "code" ? r : new PaperResult
            {
                Question = r.Question, QuestionText = q.Text, Kind = "code", Field = $"answer-{r.Question}", Heading = $"{r.Question}: {q.Text}",
                Text = MultivocalPaperParts.CodeAnswerLead(input, r.Question, q),
            });
        }
        return shown;
    }

    public static PaperSection? ConclusionSection(MultivocalPaperFile paper) =>
        string.IsNullOrWhiteSpace(paper.Conclusion) ? null : new PaperSection("Conclusion", paper.Conclusion);

    public static string ReviewLimitations(MultivocalReportInput input)
    {
        var text = new StringBuilder(
            "A language model screened the sources, scored their quality, proposed the systematic map, extracted the values, formed the themes and wrote the text; " +
            "every value and citation counts only with a quote found in the kept text, but the model's judgements were not all checked by a human reviewer. " +
            "The grey sources are not peer reviewed, and each was read as its page was kept on the access date; a page may have changed since.");
        if (input.Ledger.HasFormalPool)
        {
            var formal = MultivocalPools.For(true, input.Ledger, input.Screening, input.Quality, input.Extraction);
            if (formal.AbstractOnly > 0)
                text.Append(CultureInfo.InvariantCulture, $" Of the {formal.Extracted} academic sources extracted, {formal.AbstractOnly} were read from the abstract alone, as no open full text was found, so their findings rest on what the abstract says.");
        }
        return text.ToString();
    }

    public static string WrittenParts(MultivocalPaperFile paper)
    {
        var parts = new List<string> { "the theme sections" };
        if (!string.IsNullOrWhiteSpace(paper.Discussion))
            parts.Add(paper.Answers.Any(a => a.Kind == "written") ? "the answers to the research questions and the discussion" : "the discussion");
        if (!string.IsNullOrWhiteSpace(paper.Conclusion)) parts.Add("the limitations of the evidence, the implications and the conclusion");
        parts.Add("the title, abstract and introduction");
        return string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
    }
}
