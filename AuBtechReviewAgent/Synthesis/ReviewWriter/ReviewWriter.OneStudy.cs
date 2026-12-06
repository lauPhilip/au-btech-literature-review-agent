using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// One study is one study, not the field (issue #962). In run b0ead76c both answers rested on one paper about test
// planning for semiconductor devices, and the conclusion said "Agentic AI frameworks employ closed-loop safety planning
// mechanisms". An answer that rests on one source, and a conclusion when the whole synthesis does, names that source
// and its own setting ("one study, on semiconductor test planning, found ...") instead. The prompt rule is added only
// when every theme rests on the same one source, so the prompt of a run with more evidence is as before; the check runs
// on every answer that cites exactly one source. Both checks are soft: sent back, then kept with a note on file.
//
// A sentence states a result as true of the field when it speaks of the field ("the reviewed frameworks", "the included
// studies", "the literature", "studies show") or opens on a bare plural and a verb in its plural form ("Agentic AI
// frameworks employ ..."); one that opens on a determiner ("One study", "The authors", "Its planner") is about
// something named. The answers cite the study; the conclusion takes no citation, so it may not say "found"
// (UncitedAttribution) and names the study the way ConclusionProseRule does ("on the evidence of a single simulation
// study"). The checks are public for unit tests.
public static partial class ReviewWriter
{
    private static readonly Regex FieldWide = new(
        @"\b(?:the|these|all|most|many)\s+(?:reviewed|included|examined|surveyed|analy[sz]ed|selected|identified)\s+[\p{L}-]+s\b" +
        @"|\b(?:the|this)\s+(?:literature|field|evidence\s+base|body\s+of\s+(?:work|research|evidence))\b" +
        @"|\b(?:studies|researchers|sources|frameworks|systems)\s+(?:consistently\s+|generally\s+|typically\s+|often\s+|commonly\s+)?(?:show|find|report|agree|suggest|indicate|demonstrate|confirm)\b" +
        @"|\bacross\s+(?:the\s+)?(?:studies|sources|literature|field|frameworks)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex GeneralTruth = new(
        @"^\s*(?!(?:one|a|an|the|this|that|its|their|his|her|such|both|in|on|for|with|by|only|it|each|no|single)\b)(?:[\p{L}\p{N}][\p{L}\p{N}-]*\s+){0,3}[\p{L}-]*[^s\W]s\s+" +
        @"(?:typically\s+|generally\s+|often\s+|commonly\s+|usually\s+|largely\s+|mainly\s+)?" +
        @"(?:employ|use|rely|adopt|implement|integrate|embed|incorporate|apply|achieve|ensure|provide|combine|require|support|offer|enable|depend|tend|leverage|handle|address|include|need)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static int? OneSourceBehind(ReviewEvidence evidence)
    {
        var sources = evidence.Themes.SelectMany(t => t.Sources).Distinct().ToList();
        return sources.Count == 1 ? sources[0] : null;
    }

    public static string? FieldWideSentence(string? text) =>
        CitationSupportChecker.SplitSentences(text ?? "").FirstOrDefault(s =>
        {
            string plain = Marker.Replace(WithoutQuotes(s), " ");
            return FieldWide.IsMatch(plain) || GeneralTruth.IsMatch(plain);
        });

    public static bool SaysOneSource(string? text, WritingProfile profile) =>
        Regex.IsMatch(text ?? "", $@"\b(?:one|a\s+single|single|the\s+only|only\s+one|a\s+lone)\s+(?:[\p{{L}}-]+\s+){{0,3}}?(?:study|source|paper|article|report|{Regex.Escape(profile.Source)})\b",
            RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    private static string NameItsSetting(WritingProfile profile, bool conclusion) => conclusion
        ? $"Say on what evidence it rests and name that {profile.Source}'s own setting (for example \"on the evidence of a single {profile.Source}, on hospital scheduling, ...\", with the setting that {profile.Source} itself examined), so the reader does not take it as true of the field."
        : $"Say that one {profile.Source} found it and name that {profile.Source}'s own setting (for example \"a single {profile.Source}, on hospital scheduling, found ... [n]\", with the setting that {profile.Source} itself examined), so the reader does not take it as true of the field.";

    public static string OneSourceRule(ReviewEvidence evidence, WritingProfile profile) =>
        OneSourceBehind(evidence) is not int only ? ""
            : $" Every theme rests on one {profile.Source}, [{only}]. Wherever the answers or the conclusion use it, say so and name that {profile.Source}'s own setting, above all when it differs from the review's subject: " +
              $"an answer says \"a single {profile.Source}, on <its setting>, found ... [{only}]\", and the conclusion, which takes no citation, says \"on the evidence of a single {profile.Source}, on <its setting>, ...\". " +
              $"Never state its result as true of the field, such as \"the reviewed frameworks\", \"the literature\" or \"agentic AI frameworks employ ...\". Code sends back a sentence that does.";

    public static string? OneSourceAnswerProblem(IReadOnlyList<string>? answers, ReviewEvidence evidence, WritingProfile profile)
    {
        bool whole = OneSourceBehind(evidence) != null;
        for (int i = 0; answers != null && i < answers.Count; i++)
        {
            var cited = ThematicSynthesis.CitedIn(answers[i] ?? "").Distinct().ToList();
            if (cited.Count != 1) continue;
            if (FieldWideSentence(answers[i]) is { } wide)
                return $"answer {i + 1} rests on one {profile.Source}, [{cited[0]}], but \"{wide.Trim()}\" states its result as true of the field. {NameItsSetting(profile, false)}";
            if (whole && !SaysOneSource(answers[i], profile))
                return $"answer {i + 1} rests on the one {profile.Source} every theme rests on, [{cited[0]}], but does not say so. {NameItsSetting(profile, false)}";
        }
        return null;
    }

    public static string? OneSourceConclusionProblem(string? conclusion, ReviewEvidence evidence, WritingProfile profile)
    {
        if (OneSourceBehind(evidence) is not int only || string.IsNullOrWhiteSpace(conclusion)) return null;
        if (FieldWideSentence(conclusion) is { } wide)
            return $"every theme rests on one {profile.Source}, [{only}], but the conclusion sentence \"{wide.Trim()}\" states its result as true of the field. {NameItsSetting(profile, true)}";
        return SaysOneSource(conclusion, profile) ? null
            : $"every theme rests on one {profile.Source}, [{only}], but the conclusion does not say so. {NameItsSetting(profile, true)}";
    }
}
