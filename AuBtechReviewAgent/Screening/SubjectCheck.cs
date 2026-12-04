using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

/// <summary>
/// The subject check of the systematic screening (issue #962). In run b0ead76c a review of agentic AI frameworks
/// included a paper on test planning for semiconductor devices, because its "closed-loop adaptive test planning
/// framework" matched the word "framework" in the criteria. The screener now says first what the record itself is
/// about and whether that is the subject of the review's research questions, before it weighs the criteria; a record
/// that is not is excluded as off-topic, in code when the screener's own decision does not follow from its answer.
/// Issue #982: in run 440d4b47 the screeners took each research question's full focus as the subject and called two agent
/// frameworks off-topic because they were not about safety. The subject is the thing the review studies, the object the
/// topic and the questions share; a record on it that misses a question's focus is left to the criteria.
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
        SUBJECT CHECK (do this first, before you weigh the criteria). The reviewer typed the review's topic and research questions (use them only to find the subject):
        {reviewSubject}
        The subject is the thing the review studies: the object that the topic and the questions have in common. It is not each question's full focus: the aspect, mechanism, outcome or setting a question asks about is weighed by the criteria below, not here.
        First say in a few words what this record itself is about: its own field and what it studies. Then say whether it studies the subject: "yes", "no", or "unclear" when the title and abstract do not say.
        A record that studies the subject but misses a question's focus is "yes": weigh it on the criteria, and if it misses one, exclude it with the reason "inclusion-not-met". Say "no" only when the record studies something else, in another field, even if it shares a word with the criteria or the questions (such as "framework", "agent" or "safety"): decide Excluded with the reason "off-topic", whatever words of the criteria it matches. For example, in a review of safety mechanisms in agentic AI frameworks, the subject is agentic AI frameworks: an agent framework with no safety mechanism is "yes" and goes on to the criteria, while a test-planning framework for semiconductor chips is "no".
        "Off-topic" is a reason, not one of the reviewer's thresholds: do not call it a threshold, and name only thresholds the reviewer wrote.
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
            answer.Reasoning = $"(Excluded in code as off-topic: the screener found that what the record is about{about} is not the subject of the review, but had decided Included.) {answer.Reasoning}";
        }
        else if (answer.ExclusionReason != ExclusionReasons.OffTopic)
        {
            string was = answer.ExclusionReason == null ? "" : $" (the screener gave \"{answer.ExclusionReason}\")";
            answer.ExclusionReason = ExclusionReasons.OffTopic;
            answer.Reasoning = $"(Reason set to off-topic in code: the screener found that what the record is about{about} is not the subject of the review{was}.) {answer.Reasoning}";
        }
        return answer;
    }
}
