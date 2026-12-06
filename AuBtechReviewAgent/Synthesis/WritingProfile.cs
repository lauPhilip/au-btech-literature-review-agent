using System.Collections.Generic;

namespace AuBtechReviewAgent;

// How the writing prompts name a kind of review and its parts: the review with its article in full and in short, where
// a theme subsection and the discussion go, what one source and several are called, where the facts about the evidence
// base come from, what the excerpts are, what the discussion's paragraphs cover in order, and what the closing step's
// three paragraphs are as the review's guidelines name them. Everything else in the prompts, and every check of the
// answers, is the same for every kind of review. The defaults are the systematic review's words (PRISMA 2020), so its
// prompts stay exactly as they were; its discussion is item 23a only, with the limitations, implications, future
// research and conclusion written after it by ReviewWriter.WriteClosingAsync, and its research questions are RQ1, RQ2
// unless a review numbers them its own way (the multivocal review's "RQ1.1").
//
// Three switches are off by default so the multivocal review's prompts and closing are as before. Lean source blocks
// (ReviewEvidence.SourceBlock) give a theme prompt only the findings placed in the theme, without a codes line that
// repeats them; the multivocal review turns them on to cut the tokens it sends. Future research as EPICOT points, each
// checked in code (#850), and a conclusion of one or two paragraphs of prose that answer the research questions in turn
// and state only what the results and the discussion found, with no list of answers before it (#968), are turned on by
// the systematic review.
public sealed record WritingProfile
{
    public static readonly WritingProfile Systematic = new() { EpicotPoints = true, ConclusionAnswersQuestions = true };

    public string Review { get; init; } = "a systematic literature review";

    public string ReviewShort { get; init; } = "a systematic review";

    public string ResultsSection { get; init; } = "the Results & Synthesis section (PRISMA 2020 Item 20a)";

    public string DiscussionSection { get; init; } = "the Discussion section (PRISMA 2020 Item 23a)";

    public string Source { get; init; } = "study";
    public string Sources { get; init; } = "studies";

    public string BaseFactsFrom { get; init; } = "from the data extraction";

    public string SourceTexts { get; init; } = "excerpts from the included papers";

    public string DiscussionParts { get; init; } =
        "(a) what the themes together say about the objective, (b) where the themes connect, reinforce or contradict each other, (c) how strong the evidence behind the main findings is. Do not write the limitations, the implications, the directions for future research or a conclusion: they are separate sections written after this one.";

    public bool LeanEvidence { get; init; }

    public IReadOnlyList<string>? QuestionIds { get; init; }

    public string LimitationsPart { get; init; } = "the limitations of the evidence base (PRISMA 2020 item 23b)";
    public string ImplicationsPart { get; init; } = "the implications for practice and policy (item 23d)";
    public string FutureResearchPart { get; init; } = "the directions for future research (item 23d)";

    public bool EpicotPoints { get; init; }

    public bool ConclusionAnswersQuestions { get; init; }
}
