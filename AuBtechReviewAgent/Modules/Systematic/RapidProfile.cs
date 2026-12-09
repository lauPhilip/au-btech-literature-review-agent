using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The rapid review's fixed settings (decision 0021, docs/roadmap/rapid-review.md): a fast overview of a topic, made
// faster by cutting breadth and length, never checks. It follows the Cochrane rapid review guidance (Garritty et al.,
// 2024, BMJ 384:e076335): at most two research questions (R3.1), a year range (R3.3), at least two databases (R5), no
// citation chaining or most-cited seeds (R7), a second screening of a 20% audit sample plus every include and unsure
// record, with every record screened twice when the audit's kappa is below 0.8 (R8, R9), and at most three themes. English
// only and 50 records per source are Lau's provisional defaults. The year range needs a one-line reason (R3.3 to R3.5,
// #1430), at most MaxYearReason characters, which the protocol and the limitations quote as the reviewer's words. Who the
// overview is for is optional (PRISMA-RR item 3, #1460), at most MaxAudience characters, quoted in the protocol and the scope. The shortcuts are fixed in code, not chosen per run, so
// every rapid run is comparable and its limitations can be written in code. Problems names each broken rule in plain
// words, starting with the form field's label where there is one, so the form can take the reviewer to the field.
public static class RapidProfile
{
    public const string Key = "rapid";
    public const int MaxResearchQuestions = 2;
    public const int MinSources = 2;
    public const int MaxRecordsPerSource = 50;
    public const int MaxThemes = 3;
    public const double AuditShare = 0.2;
    public const double KappaForSingleScreening = 0.8;
    public const string Language = "English";
    public const int MaxYearReason = 300;
    public const int MaxAudience = 200;
    public const string AudienceLabel = "Who is this overview for";

    public static bool Applies(ReviewRequest request) => IsRapid(request.Method);

    public static bool IsRapid(string? method) => (method ?? "").Trim().Equals(Key, System.StringComparison.OrdinalIgnoreCase);

    public static int ThemeCap(int configured) => System.Math.Clamp(configured, 2, MaxThemes);

    public static IReadOnlyList<string> Problems(ReviewRequest request)
    {
        var problems = new List<string>();
        int questions = request.ResearchQuestions?.Count(q => !string.IsNullOrWhiteSpace(q)) ?? 0;
        if (questions > MaxResearchQuestions)
            problems.Add($"Research questions: a rapid review answers at most {MaxResearchQuestions}; there are {questions}.");
        if (request.SelectedSources != null && request.SelectedSources.Count(s => !string.IsNullOrWhiteSpace(s)) < MinSources)
            problems.Add($"Databases: a rapid review searches at least {MinSources}, so a study indexed in only one is not missed.");
        if (request.MaxResultsPerSource > MaxRecordsPerSource)
            problems.Add($"Records per database: a rapid review takes at most {MaxRecordsPerSource}; {request.MaxResultsPerSource} were asked for.");
        if (request.YearFrom <= 0 || request.YearTo <= 0)
            problems.Add("Years: a rapid review needs a year range, from and to.");
        else if (string.IsNullOrWhiteSpace(request.YearReason))
            problems.Add("Why these years: a rapid review states in one line why it searches only these years.");
        if (request.CitationChaining)
            problems.Add("Citation chaining is off in a rapid review; untick it, or run a systematic review.");
        return problems;
    }
}
