using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The parts of a rapid review's brief that are written in code (decision 0021, docs/roadmap/rapid-review.md): the gaps
// section that takes the place of a discussion and a conclusion. It names, from the run's codebook, the themes that rest
// on one study, the research questions no included study spoke to, and the included studies that fit no theme, then
// says that a rapid search can miss what a full one would find. Theme names and questions come from the run and are
// quoted as data. With no codebook it says that no gaps can be named. A brief writes no discussion, so its coverage note
// says what its findings cite (Citing, #1448).
public static class RapidBriefText
{
    public const string GapsHeading = "Gaps in the evidence";

    public const string Citing = "The findings";

    public static string Gaps(ThematicCodebook? book, int included)
    {
        var sentences = new List<string>();
        if (book is not { Themes.Count: > 0 })
            sentences.Add("The included studies could not be grouped into themes, so no gaps can be named from them.");
        else
        {
            var thin = book.Themes.Where(t => t.Studies.Distinct().Count() == 1).Select(t => $"“{t.Name.Trim()}”").ToList();
            if (thin.Count == 1) sentences.Add($"The theme {thin[0]} rests on one study, so it is the thinnest part of this overview.");
            else if (thin.Count > 1) sentences.Add($"The themes {Join(thin)} rest on one study each, so they are the thinnest part of this overview.");
            foreach (var q in book.Unanswered ?? new List<UnansweredQuestion>())
                sentences.Add($"No included study spoke to the research question “{q.Question.Trim()}”.");
            int unplaced = book.Uncoded.Select(u => u.Reference).Distinct().Count();
            if (unplaced > 0)
                sentences.Add($"{unplaced} of the {included} included {(included == 1 ? "study fits" : "studies fit")} no theme, so what {(unplaced == 1 ? "it reports is" : "they report is")} not summarised here.");
            if (sentences.Count == 0)
                sentences.Add(book.Themes.Count == 1 ? "The one theme rests on more than one study, and every included study fits it."
                    : $"Each of the {book.Themes.Count} themes rests on more than one study, and every included study fits a theme.");
        }
        sentences.Add("A rapid review searches fewer sources and screens most records once, so a gap named here may be a gap in this search rather than in the literature.");
        return string.Join(" ", sentences);
    }

    private static string Join(List<string> parts) =>
        parts.Count == 2 ? $"{parts[0]} and {parts[1]}" : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
}
