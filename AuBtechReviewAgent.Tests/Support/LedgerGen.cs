using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using FsCheck;
using FsCheck.Fluent;

namespace AuBtechReviewAgent.Tests;

// Random but valid review ledgers and codebook answers for the property tests of the review's bookkeeping (issues
// #1016 and #1018), built from the real types. A ledger is drawn from one seed that FsCheck picks: its counters balance
// the way a run's do (every identified record is removed before screening, excluded or included), its screening logs
// carry the exclusion reasons behind the counters, and counts run from 0 to about 1,000 with 0, 1 and 2 drawn often,
// since the edges are where wording and sums go wrong. A failing case prints its seed, which replays it. CountWording
// is the oracle for numbers in text written in code: a noun after a count agrees with it, and no sentence opens on a
// numeral. A cited text is a few sentences of clauses, each ending on a marker of one to three numbers or ranges, some
// of them outside the reference list, joined by the links the citation split cuts at.
public static class LedgerGen
{
    public sealed record Ledger(int Seed, ReviewState State)
    {
        public override string ToString() => $"seed {Seed}: {JsonSerializer.Serialize(State.Stats)}";
    }

    public static int Count(Random r, int max) => r.Next(6) switch
    {
        0 => 0,
        1 => Math.Min(1, max),
        2 => Math.Min(2, max),
        3 => r.Next(Math.Min(max, 20) + 1),
        _ => r.Next(max + 1),
    };

    private static int[] Split(Random r, int total, int parts)
    {
        var cuts = Enumerable.Range(0, parts - 1).Select(_ => r.Next(3) == 0 ? 0 : r.Next(total + 1)).OrderBy(c => c).ToList();
        cuts.Insert(0, 0);
        cuts.Add(total);
        return Enumerable.Range(0, parts).Select(i => cuts[i + 1] - cuts[i]).ToArray();
    }

    private static readonly string[] Sources = { "arXiv API", "OpenAlex", "IEEE Xplore API", "Semantic Scholar", @"Evil\input{x} & 50% ~" };

    private static readonly string[] ReasonKeys = ExclusionReasons.ModelKeys.Concat(new[] { ExclusionReasons.ByReviewer, ExclusionReasons.Unspecified, "" }).ToArray();

    private static readonly string[] NotRetrieved = { "none (download failed: 403)", "none (no open-access copy known)", "none" };

    public static ReviewState Build(Random r)
    {
        var state = new ReviewState();
        foreach (string source in Sources.OrderBy(_ => r.Next()).Take(1 + r.Next(Sources.Length)))
            state.SearchLogs.Add(new PlatformSearchLog { SourceName = source, PapersFound = Count(r, 300) });
        var s = state.Stats;
        s.IdentifiedViaCitations = Count(r, 100);
        s.IdentifiedViaSeedChaining = Count(r, s.IdentifiedViaCitations);
        if (s.IdentifiedViaCitations > 0) state.SearchLogs.Add(new PlatformSearchLog { SourceName = "OpenAlex (citation chaining)", PapersFound = s.IdentifiedViaCitations });
        s.TotalIdentified = state.SearchLogs.Sum(l => l.PapersFound);
        var removed = Split(r, s.TotalIdentified, 5);
        (s.DuplicatesRemoved, s.OutsideDateRange, s.CappedBeyondMaxResults, s.ScreeningErrors, s.Screened) = (removed[0], removed[1], removed[2], removed[3], removed[4]);
        var screened = Split(r, s.Screened, 3);
        (s.FailedPeerReviewCheck, s.Excluded, s.Included) = (screened[0], screened[1], screened[2]);
        s.PassedPeerReviewCheck = s.Excluded + s.Included;
        int retracted = Count(r, s.Excluded);
        int n = 0;
        ScreeningLog Log(string decision, string? reason) => new($"p{++n}", $"Paper {n}", decision, "r", "", "", ExclusionReason: reason);
        state.Phases.Screening.AddRange(Enumerable.Range(0, s.FailedPeerReviewCheck).Select(_ => Log("Excluded", ExclusionReasons.NotPeerReviewed)));
        state.Phases.Screening.AddRange(Enumerable.Range(0, retracted).Select(_ => Log("Excluded", ExclusionReasons.Retracted)));
        state.Phases.Screening.AddRange(Enumerable.Range(0, s.Excluded - retracted).Select(_ => Log("Excluded", ReasonKeys[r.Next(ReasonKeys.Length)] is { Length: > 0 } k ? k : null)));
        state.Phases.Screening.AddRange(Enumerable.Range(0, s.Included).Select(_ => Log("Included", null)));
        s.FullTextRetrieved = Count(r, s.Included);
        for (int i = 0; i < s.Included; i++)
            state.FullTextSources[$"i{i}"] = i < s.FullTextRetrieved ? "unpaywall" : NotRetrieved[r.Next(NotRetrieved.Length)];
        if (r.Next(4) == 0 && s.Included > s.FullTextRetrieved) state.FullTextSources["extra"] = NotRetrieved[0];
        s.DualScreened = r.Next(2) == 0 ? 0 : Count(r, s.Screened);
        s.ScreeningDisagreements = Count(r, s.DualScreened);
        s.ScreeningKappa = s.DualScreened == 0 || r.Next(3) == 0 ? null : Math.Round(r.NextDouble() * 2 - 1, 2);
        s.UncertainDecisions = Count(r, s.Screened);
        s.InjectionSuspected = Count(r, s.UncertainDecisions);
        s.CacheHits = Count(r, 1000);
        s.HumanReviewed = Count(r, s.Screened);
        s.HumanOverrides = Count(r, s.HumanReviewed);
        return state;
    }

    public static Arbitrary<Ledger> Ledgers { get; } = Arb.From(Gen.Choose(0, int.MaxValue - 1).Select(seed => new Ledger(seed, Build(new Random(seed)))));

    public sealed record CodebookCase(int Seed, int Included, List<ThematicCode> Codes, string Answer)
    {
        public override string ToString() => $"seed {Seed}: {Included} included, codes {string.Join(", ", Codes.Select(c => $"{c.Id}:{c.Reference}"))}, answer {Answer}";
    }

    private static string Spelled(Random r, string id) => r.Next(4) switch { 0 => id.ToLowerInvariant(), 1 => $" {id} ", _ => id };

    public static CodebookCase BuildCodebook(int seed)
    {
        var r = new Random(seed);
        int included = 1 + r.Next(14);
        var coded = Enumerable.Range(1, included).Where(_ => r.Next(5) > 0).ToList();
        if (coded.Count == 0) coded.Add(1 + r.Next(included));
        var codes = coded.SelectMany(s => Enumerable.Range(0, 1 + r.Next(3)).Select(_ => new ThematicCode { Reference = s, Label = $"finding of {s}" })).ToList();
        for (int i = 0; i < codes.Count; i++) codes[i].Id = $"C{i + 1}";
        int max = ThematicSynthesis.ThemeRange(coded.Count, 8).Max;
        var themes = Enumerable.Range(0, 1 + r.Next(max)).Select(_ => codes.Where(_ => r.Next(3) == 0).Select(c => c.Id).ToList()).ToList();
        foreach (var t in themes.Where(t => t.Count == 0)) t.Add(codes[r.Next(codes.Count)].Id);
        var unassigned = new List<string>();
        foreach (int s in coded.Where(s => !themes.Any(t => t.Any(id => codes.First(c => c.Id == id).Reference == s))))
        {
            var own = codes.Where(c => c.Reference == s).Select(c => c.Id).ToList();
            if (r.Next(2) == 0) unassigned.AddRange(own); else themes[r.Next(themes.Count)].Add(own[0]);
        }
        unassigned.AddRange(codes.Where(_ => r.Next(8) == 0).Select(c => c.Id));
        int StudyOf(string id) => codes.First(c => c.Id == id).Reference;
        var merged = themes.GroupBy(t => t.Select(StudyOf).Distinct().Count() == 1 ? StudyOf(t[0]) : -themes.IndexOf(t) - 1)
            .Select(g => g.SelectMany(t => t).Distinct().ToList()).ToList();
        if (coded.Count == 1) merged = new() { merged.SelectMany(t => t).Distinct().ToList() };
        var answer = new
        {
            themes = merged.Select((t, i) => new { name = $"Theme {i + 1}", description = "d", codes = t.Select(id => Spelled(r, id)).ToList(), singleStudyReason = "Only it covers this part." }),
            unassigned = unassigned.Distinct().Select(id => new { code = Spelled(r, id), reason = r.Next(3) == 0 ? "" : $"Not about the aim ({id})." }),
        };
        return new CodebookCase(seed, included, codes, JsonSerializer.Serialize(answer));
    }

    public static Arbitrary<CodebookCase> Codebooks { get; } = Arb.From(Gen.Choose(0, int.MaxValue - 1).Select(BuildCodebook));

    public sealed record CitedText(int Seed, int References, string Text)
    {
        public override string ToString() => $"seed {Seed}, {References} references: {Fuzz.Escape(Text)}";
    }

    private static readonly string[] Links = { ", and ", "; ", ", whereas ", " and ", ", but ", " while ", " " };

    private static readonly string[] Words = { "agents", "log", "every", "call", "audits", "replay", "failures", "loops", "recover", "faults" };

    private static string Marker(Random r, int references)
    {
        string Part()
        {
            int a = r.Next(references + 6);
            return r.Next(4) > 0 ? a.ToString(CultureInfo.InvariantCulture) : $"{a}{(r.Next(2) == 0 ? "-" : "–")}{r.Next(references + 12)}";
        }
        return "[" + string.Join(", ", Enumerable.Range(0, 1 + r.Next(3)).Select(_ => Part())) + "]";
    }

    public static CitedText BuildCitedText(int seed)
    {
        var r = new Random(seed);
        int references = 1 + r.Next(30);
        var sentences = Enumerable.Range(0, 1 + r.Next(4)).Select(_ =>
        {
            var clauses = Enumerable.Range(0, 1 + r.Next(4)).Select(_ =>
                string.Join(" ", Enumerable.Range(0, 2 + r.Next(3)).Select(_ => Words[r.Next(Words.Length)])) + " " + Marker(r, references)).ToList();
            string body = clauses[0];
            for (int i = 1; i < clauses.Count; i++) body += Links[r.Next(Links.Length)] + clauses[i];
            return char.ToUpperInvariant(body[0]) + body[1..] + ".";
        });
        return new CitedText(seed, references, string.Join(" ", sentences));
    }

    public static Arbitrary<CitedText> CitedTexts { get; } = Arb.From(Gen.Choose(0, int.MaxValue - 1).Select(BuildCitedText));

    private static readonly (string One, string Many)[] Nouns =
    {
        ("record", "records"), ("study", "studies"), ("decision", "decisions"), ("disagreement", "disagreements"), ("code", "codes"),
        ("theme", "themes"), ("sentence", "sentences"), ("reference", "references"), ("source", "sources"), ("screening decision", "screening decisions"),
    };

    private static readonly Regex CountedNoun = new(
        @"\b(?<n>\d+) (?:included )?(?<noun>" + string.Join("|", Nouns.SelectMany(p => new[] { p.Many, p.One }).Select(Regex.Escape)) + @")\b", RegexOptions.Compiled);

    private static readonly Regex CountedVerb = new(@"\b(?<n>\d+) (?<verb>was|were)\b", RegexOptions.Compiled);

    private static readonly Regex NumeralOpening = new(@"(?:^|[.!?]\s+)(?<n>\d[\d,]*)", RegexOptions.Compiled);

    public static List<string> CountWording(string text)
    {
        var problems = new List<string>();
        foreach (Match m in NumeralOpening.Matches(text)) problems.Add($"a sentence opens on the numeral {m.Groups["n"].Value}");
        foreach (Match m in CountedNoun.Matches(text))
        {
            bool one = m.Groups["n"].Value == "1";
            string noun = m.Groups["noun"].Value;
            if (Nouns.Any(p => (one ? p.Many : p.One) == noun) && !Nouns.Any(p => (one ? p.One : p.Many) == noun))
                problems.Add($"\"{m.Value}\" does not agree");
        }
        foreach (Match m in CountedVerb.Matches(text))
            if ((m.Groups["n"].Value == "1") != (m.Groups["verb"].Value == "was")) problems.Add($"\"{m.Value}\" does not agree");
        return problems;
    }

    public static int Number(string text, string pattern) =>
        int.Parse(Regex.Match(text, pattern).Groups[1].Value, CultureInfo.InvariantCulture);
}
