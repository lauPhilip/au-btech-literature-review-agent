using System.Collections.Generic;
using System.Linq;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Secondary studies (reviews of other studies) are their own class, decided in code from the paper's own words (its
/// title, or a verified quote of its method), so Table A.2, the methods and the answers to the research questions can say
/// that they add no new evidence. The model's study type alone never decides it (AGENTS.md rule 1).
/// </summary>
public class SecondaryStudyTests
{
    private static StudyExtraction Study(string title, string studyType = "", string methodQuote = "", bool verified = true, int number = 1) => new()
    {
        ReferenceNumber = number,
        Title = title,
        StudyType = studyType,
        Method = new EvidencedValue { Value = "method", Quote = methodQuote, QuoteVerified = verified },
    };

    [Theory]
    [InlineData("A systematic mapping study of LLM testing", "systematic review")]
    [InlineData("A Survey on Large Language Model based Autonomous Agents", "survey")]
    [InlineData("A comprehensive survey of retrieval-augmented generation", "survey")]
    [InlineData("Agent memory: a scoping review", "scoping review")]
    [InlineData("Prompting for code: a meta-analysis", "meta-analysis")]
    public void A_title_that_names_a_review_makes_it_secondary(string title, string expected)
    {
        var found = SecondaryStudy.Classify(Study(title, studyType: "position paper"));
        Assert.Equal(expected, found?.Kind);
        Assert.Equal("title", found?.Basis);
        Assert.Equal(title, found?.Text);
    }

    [Theory]
    [InlineData("Developers' use of AI assistants")]
    [InlineData("A survey of 200 practitioners on code review")]
    [InlineData("Peer review in open source")]
    public void A_primary_title_is_not_secondary(string title) => Assert.Null(SecondaryStudy.KindInTitle(title));

    [Theory]
    [InlineData("Studies that are not primary research; studies not in English.", "Studies that are not primary research;")]
    [InlineData("Non-English papers\n- Secondary studies such as reviews", "Secondary studies such as reviews")]
    [InlineData("Papers about chemistry. Systematic reviews and meta-analyses.", "Systematic reviews and meta-analyses.")]
    [InlineData("Literature surveys", "Literature surveys")]
    [InlineData("Review articles or editorials", "Review articles or editorials")]
    [InlineData("Papers that are not peer-reviewed; grey literature.", null)]
    [InlineData("Peer review studies of manuscripts", null)]
    [InlineData("Questionnaire surveys of users", null)]
    [InlineData("", null)]
    public void The_exclusion_criterion_that_leaves_out_reviews_is_found(string criteria, string? expected) =>
        Assert.Equal(expected, SecondaryStudy.ExcludingCriterion(criteria));

    [Fact]
    public void A_verified_method_quote_counts_when_the_model_also_calls_it_a_review()
    {
        const string quote = "We conducted a systematic literature review of 45 papers.";
        var found = SecondaryStudy.Classify(Study("Agents in software engineering", "systematic literature review", quote));
        Assert.Equal(("systematic review", "method quote", quote), found);
    }

    [Theory]
    [InlineData("systematic literature review", "The data analysis stage integrates both quantitative and qualitative data of the 25 primary sources.", true, "systematic review")]
    [InlineData("systematic literature review", "The data analysis stage integrates data of the 25 primary sources.", false, null)]
    [InlineData("interview study", "We compared the 25 primary sources with the interview data.", true, null)]
    [InlineData("case study", "Interviews with 12 engineers were coded.", true, null)]
    public void A_verified_sample_quote_naming_primary_sources_counts_with_a_review_study_type(string studyType, string sampleQuote, bool verified, string? expected)
    {
        var e = Study("Agents in test authoring", studyType, "The thematic analysis of extracted data resulted in a four-dimensional taxonomy.");
        e.Sample = new EvidencedValue { Value = "25 primary sources", Quote = sampleQuote, QuoteVerified = verified };
        Assert.Equal(expected, SecondaryStudy.Classify(e)?.Kind);
    }

    [Fact]
    public void The_study_type_alone_never_makes_a_study_secondary()
    {
        // No quote names a review: the model's label is not evidence from the paper.
        Assert.Null(SecondaryStudy.Classify(Study("Agents in software engineering", "systematic review", "We ran 12 interviews.")));
        // The quote names a review but was not found in the paper's text.
        Assert.Null(SecondaryStudy.Classify(Study("Agents in software engineering", "systematic review", "We conducted a systematic review.", verified: false)));
        // The quote mentions an earlier review, but the model called the study primary.
        Assert.Null(SecondaryStudy.Classify(Study("Agents in software engineering", "interview study", "Following a systematic review, we interviewed 12 engineers.")));
    }

    [Theory]
    [InlineData("literature review", "not_empirical", "", "literature review")]
    [InlineData("literature review", "quantitative_nonrandomized", "", null)]
    [InlineData("position paper", "not_empirical", "", null)]
    [InlineData("literature review", "not_empirical", "The proposed framework is evaluated on two public data sets.", null)]
    [InlineData("systematic literature review", "not_empirical", "Our proposed taxonomy organises the 40 primary studies.", "systematic review")]
    public void A_review_study_type_counts_when_the_appraisal_found_the_study_not_empirical(string studyType, string category, string findingQuote, string? expected)
    {
        var e = Study("Alert fatigue in security operations", studyType, "not reported", verified: false);
        e.AppraisalCategory = category;
        if (findingQuote.Length > 0) e.KeyFindings.Add(new EvidencedValue { Value = "a finding", Quote = findingQuote, QuoteVerified = true });
        var found = SecondaryStudy.Classify(e);
        Assert.Equal(expected, found?.Kind);
        if (expected != null && findingQuote.Length == 0) Assert.Equal("study type", found?.Basis);
    }

    [Fact]
    public void A_failed_extraction_is_not_judged() =>
        Assert.Null(SecondaryStudy.KindOf(new StudyExtraction { Title = "A systematic review of agents", Error = "failed" }));

    [Fact]
    public void The_methods_sentence_names_each_secondary_study()
    {
        var secondary = SecondaryStudy.In(new[]
        {
            Study("Prompting for code: a meta-analysis", number: 4),
            Study("Agents", "systematic review", "We conducted a systematic review of 30 studies.", number: 2),
            Study("Agents in practice", "case study", "We studied one firm.", number: 3),
        });
        Assert.Equal(new[] { 2, 4 }, secondary.Keys);
        string text = SecondaryStudy.MethodsSentence(secondary);
        Assert.StartsWith("Two included studies are secondary studies, reviews of other studies (a systematic review [2], a meta-analysis [4]), decided in code from each title or from a quote of the method, sample or findings, found word for word in the study's text, that names a review design or the primary studies it reviews, together with a study type that names a review design, or from a study type that names a review design when the appraisal found the study not empirical.", text);
        Assert.Contains("labelled as secondary in Table A.2", text);
        Assert.Equal("", SecondaryStudy.MethodsSentence(new SortedDictionary<int, string>()));
    }

    [Fact]
    public void An_answer_that_rests_only_on_a_review_is_marked()
    {
        var secondary = new Dictionary<int, string> { [2] = "systematic review" };
        Assert.Equal("This answer rests only on a systematic review [2], a secondary study that summarises other studies; no primary study included in this review supports it.",
            SecondaryStudy.AnswerNote("Agents fail mostly on context [2].", secondary));
        Assert.StartsWith("This answer also cites a systematic review [2]",
            SecondaryStudy.AnswerNote("Agents fail on context [2] and on tools [5].", secondary));
        Assert.Null(SecondaryStudy.AnswerNote("Agents fail on tools [5].", secondary));
        Assert.Null(SecondaryStudy.AnswerNote("Agents fail on tools [2].", null));
    }

    [Fact]
    public void The_article_info_counts_the_same_secondary_studies_as_the_methods()
    {
        var review = Study("Agent safety on Zenodo", "systematic literature review", number: 3);
        var all = new[]
        {
            Study("A framework", "system description", number: 1),
            Study("Guardrails for agents", "case study", number: 2),
            review,
        };
        Assert.Equal(0, SecondaryStudy.ReviewCount(all));
        review.AppraisalCategory = "not_empirical";
        Assert.Equal(1, SecondaryStudy.ReviewCount(all));
        Assert.Equal(SecondaryStudy.In(all).Count, SecondaryStudy.ReviewCount(all));
        // A bare "survey" names questionnaires too, so it is not counted; a title that names a review is.
        Assert.Equal(1, SecondaryStudy.ReviewCount(all.Append(Study("Questionnaire on tools", "survey", number: 4))));
        Assert.Equal(2, SecondaryStudy.ReviewCount(all.Append(Study("Agent memory: a scoping review", "position paper", number: 4))));
        Assert.Equal(0, SecondaryStudy.ReviewCount(null));
    }
}
