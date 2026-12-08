using System.Linq;

namespace AuBtechReviewAgent;

// The model's share of an abstract written to the PRISMA 2020 for Abstracts frame (issue #1030). With an AbstractFrame
// the front-matter call asks for four parts instead of one paragraph: the background, the findings that follow the
// counts, the limitations of the evidence and the interpretation. The objectives, methods, counts, funding and
// registration are written in code and shown to the model only as context, so it repeats none of them. All four parts
// are required; the parts are joined under their headings and checked like the one-paragraph abstract (numbers,
// citations, hedges, overclaims), and a module's abstract rule reads the whole assembled abstract. The model's parts
// may use the words the frame leaves of AbstractFrame.WordLimit (at least AbstractFrame.MinModelWords); a longer answer
// is sent back as a soft check. The findings start with what the studies found: the prompt says the counts already give
// the records identified, removed and screened (issue #1115). An interpretation sentence that says a findings sentence
// again nearly word for word (IsNearVerbatim) is sent back once as a soft check (#1204), and so is one that says a
// sentence of the conclusion again, since the conclusion is written first and the reader meets both (El-Attar rerun
// 71a8ec8c, line 639 against line 124). Without a frame nothing here
// applies and the prompt is as before.
public static partial class ReviewWriter
{
    public const string StructuredAbstractFields = "\"background\":\"...\",\"results\":\"...\",\"limitations\":\"...\",\"interpretation\":\"...\"";

    public static string StructuredAbstractRule(AbstractFrame frame) =>
        "The abstract follows PRISMA 2020 for Abstracts. Code writes its objectives, methods, the counts of records and studies that open its results, its funding and its registration, as given here: "
        + frame.CodeText + " "
        + $"Do not repeat any of them. Write only four parts, {frame.ModelWordBudget} words or fewer together: "
        + "\"background\": one or two sentences on the problem the review addresses; "
        + "\"results\": the main findings, by theme or by research question, as the answers give them, in two to four sentences that follow the counts; the counts already give the records identified, removed and screened, the studies included and the themes, so do not state them again and start with what the studies found; "
        + "\"limitations\": one or two sentences on the limitations of the evidence, such as how the studies were designed or read and how certain the answers are; "
        + "\"interpretation\": one or two sentences on what the findings mean together, ending on the conclusion's reading.";

    private static string? FramedPartsProblem(FrontMatterAnswer a, AbstractFrame? frame)
    {
        if (frame == null) return null;
        var parts = new[] { a.Background, a.Results, a.Limitations, a.Interpretation };
        if (parts.Any(string.IsNullOrWhiteSpace))
        {
            a.Abstract = null;
            return "\"background\", \"results\", \"limitations\" and \"interpretation\" must all be given; the rest of the abstract is written in code.";
        }
        a.Abstract = AbstractFrame.ModelText(a.Background, a.Results, a.Limitations, a.Interpretation);
        return null;
    }

    public static string? InterpretationRepeatsProblem(string? results, string? interpretation, string? conclusion = null)
    {
        var findings = CitationSupportChecker.SplitSentences(results ?? "");
        var concluded = CitationSupportChecker.SplitSentences(conclusion ?? "");
        foreach (var sentence in CitationSupportChecker.SplitSentences(interpretation ?? ""))
        {
            if (findings.FirstOrDefault(f => IsNearVerbatim(sentence, f)) is { } same)
                return $"the interpretation says the findings sentence \"{same}\" again; say what the findings mean together instead.";
            if (concluded.FirstOrDefault(c => IsNearVerbatim(sentence, c)) is { } closing)
                return $"the interpretation says the conclusion's sentence \"{closing}\" again; give the same reading in other words, shorter, for a reader who reads only the abstract.";
        }
        return null;
    }

    public static string? AbstractLengthProblem(string? modelText, AbstractFrame? frame)
    {
        if (frame == null) return null;
        int words = AbstractFrame.WordCount(string.Join(" ", AbstractParts.Split(modelText).Select(p => p.Text)));
        return words <= frame.ModelWordBudget ? null
            : $"the four parts of the abstract have {words} words together; the parts written in code leave {frame.ModelWordBudget}, so shorten them to fit.";
    }
}
