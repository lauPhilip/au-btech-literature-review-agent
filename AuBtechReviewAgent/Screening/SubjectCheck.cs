using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// The subject check of the systematic screening (issue #962). In run b0ead76c a review of agentic AI frameworks
/// included a paper on test planning for semiconductor devices, because its "closed-loop adaptive test planning
/// framework" matched the word "framework" in the criteria. The screener now says first what the record itself is
/// about and whether that is the subject of the review's research questions, before it weighs the criteria; a record
/// that is not is excluded as off-topic, in code when the screener's own decision does not follow from its answer.
/// </summary>
public static class SubjectCheck
{
    public const string Yes = "yes", No = "no", Unclear = "unclear";

    /// <summary>
    /// What the screening prompt is given to find the review's subject in: the topic and the research questions, one per
    /// line, or the topic alone when there are no questions.
    /// </summary>
    public static string ReviewSubject(IReadOnlyList<string>? questions, string topic)
    {
        var given = (questions ?? new List<string>()).Where(q => !string.IsNullOrWhiteSpace(q)).Select(q => q.Trim()).ToList();
        string t = (topic ?? "").Trim();
        if (given.Count == 0) return t;
        var lines = given.Select((q, i) => $"RQ{i + 1}: {q}");
        return string.Join("\n", t.Length == 0 ? lines : lines.Prepend($"Topic: {t}"));
    }

    /// <summary>The step the systematic screening prompt starts with, for both screeners, before the criteria.</summary>
    public static string Procedure(string reviewSubject) => $"""
        SUBJECT CHECK (do this first, before you weigh the criteria). The review's subject is set by its research questions, or by its topic when it has none (typed by the reviewer; use it only as the subject):
        {reviewSubject}
        First say in a few words what this record itself is about: its own field and what it studies. Then say whether that is the subject of the research questions: "yes", "no", or "unclear" when the title and abstract do not say. A record that shares a word with the criteria or the questions (such as "framework", "agent" or "safety") but studies something else, in another field, is not about the subject: decide Excluded with the reason "off-topic", whatever words of the criteria it matches. Only a record about the subject goes on to the criteria below.
        """;

    /// <summary>The extra fields of the systematic screening answer.</summary>
    public const string AnswerField = """
        Add to that JSON object the fields "recordSubject": "what the record itself is about, in a few words" and "onSubject": "yes, no or unclear".
        """;

    /// <summary>
    /// The problem with the subject fields of an answer, or null. They are optional, so an older answer stays valid; when
    /// "onSubject" is there it must be yes, no or unclear and come with the record's subject.
    /// </summary>
    public static string? Problem(ScreeningAnswer answer)
    {
        if (string.IsNullOrWhiteSpace(answer.OnSubject)) return null;
        if (!LlmJson.OneOf(answer.OnSubject.Trim(), Yes, No, Unclear)) return "onSubject must be \"yes\", \"no\" or \"unclear\".";
        if (string.IsNullOrWhiteSpace(answer.RecordSubject)) return "recordSubject must say in a few words what the record itself is about.";
        return null;
    }

    /// <summary>
    /// Decides in code when the screener's decision does not follow from its subject check: a record it found not to be
    /// about the review's subject is excluded as off-topic. The change is written into the reasoning, so the decision on
    /// file says why.
    /// </summary>
    public static ScreeningAnswer Apply(ScreeningAnswer answer)
    {
        answer.RecordSubject = string.IsNullOrWhiteSpace(answer.RecordSubject) ? null : answer.RecordSubject.Trim();
        answer.OnSubject = string.IsNullOrWhiteSpace(answer.OnSubject) ? null : answer.OnSubject.Trim().ToLowerInvariant();
        if (answer.OnSubject != No) return answer;
        string about = answer.RecordSubject == null ? "" : $" (\"{answer.RecordSubject}\")";
        if (answer.IsIncluded)
        {
            answer.Decision = "Excluded";
            answer.ExclusionReason = ExclusionReasons.OffTopic;
            answer.Reasoning = $"(Excluded in code as off-topic: the screener found that what the record is about{about} is not the subject of the research questions, but had decided Included.) {answer.Reasoning}";
        }
        else if (answer.ExclusionReason != ExclusionReasons.OffTopic)
        {
            string was = answer.ExclusionReason == null ? "" : $" (the screener gave \"{answer.ExclusionReason}\")";
            answer.ExclusionReason = ExclusionReasons.OffTopic;
            answer.Reasoning = $"(Reason set to off-topic in code: the screener found that what the record is about{about} is not the subject of the research questions{was}.) {answer.Reasoning}";
        }
        return answer;
    }
}
