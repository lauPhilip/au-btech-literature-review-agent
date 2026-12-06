using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Two parts of check 8 (references) that guard against a reference that is not real. First, the reference reality
// check (ReferenceRealityCheck.cs): a reference whose title or first author differs from its record at Crossref,
// OpenAlex or arXiv is a fault, one that differs only in its year, was not found or could not be checked is a note.
// Second, the model's prose: a sentence that names an author with a year ("Smith et al. (2023)", "Smith and Lee,
// 2021", "(Smith, 2023)") must name an entry's first author with that entry's year, or the reader is pointed at a work
// the reference list does not hold. Months and other capitalised words that often stand before a year are not names.
// Only model-written parts are read, each as a whole, since the sentence splitter ends a sentence at "et al."; both
// checks are soft and change nothing in the paper.
public static partial class PaperSelfCheck
{
    private const string NamePattern = @"\p{Lu}\p{Ll}[\p{L}'’\-]*";
    private const string YearPattern = @"(?<year>(?:19|20)\d{2})[a-z]?";

    private static readonly Regex AuthorYear = new(
        $@"(?<name>{NamePattern})(?:\s+et\s+al\.?|\s+(?:and|&)\s+{NamePattern})(?:,|\s)\s*\(?{YearPattern}\)?" +
        $@"|(?<name>{NamePattern})\s+\({YearPattern}\)" +
        $@"|\((?<name>{NamePattern}),\s*{YearPattern}\)",
        RegexOptions.Compiled);

    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December",
        "In", "Since", "By", "Until", "From", "Before", "After", "During", "Through", "Between", "Spring", "Summer", "Autumn", "Fall", "Winter",
        "Version", "Release", "Edition", "Year", "Published", "Updated",
    };

    public static List<(string Name, int Year, string Text)> AuthorYearMentions(string sentence) =>
        AuthorYear.Matches(sentence ?? "")
            .Where(m => !NotNames.Contains(m.Groups["name"].Value))
            .Select(m => (m.Groups["name"].Value, int.Parse(m.Groups["year"].Value, System.Globalization.CultureInfo.InvariantCulture), m.Value.Trim()))
            .ToList();

    internal static string FirstAuthorOf(string apaText)
    {
        string authors = (apaText ?? "").Split('(')[0];
        int comma = authors.IndexOf(',');
        return (comma > 0 ? authors[..comma] : authors).Trim().TrimEnd('.').Trim();
    }

    internal static List<CheckEvidence> AuthorYearEvidence(PaperCheckInput input)
    {
        var listed = input.References.Select(r => (Family: ReferenceRealityCheck.Words(FirstAuthorOf(r.Text)).ToHashSet(), r.Year, r.Number)).ToList();
        var evidence = new List<CheckEvidence>();
        foreach (var part in input.Written)
            foreach (var (name, year, text) in AuthorYearMentions(part.Text))
                {
                    string sentence = CitationSupportChecker.SplitSentences(part.Text).FirstOrDefault(x => x.Contains(name, StringComparison.Ordinal)
                        && x.Contains(year.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)) ?? text;
                    var words = ReferenceRealityCheck.Words(name).ToList();
                    var sameName = listed.Where(l => words.Count > 0 && words.All(l.Family.Contains)).ToList();
                    if (sameName.Any(l => l.Year == year)) continue;
                    string why = sameName.Count == 0
                        ? $"Names \"{text}\", but no entry in the reference list has {name} as its first author."
                        : $"Names \"{text}\", but the entries with {name} as first author are from {string.Join(" and ", sameName.Select(l => l.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "no year").Distinct())} ({RefList(sameName.Select(l => l.Number))}).";
                    evidence.Add(new(part.Name, part.Field, Short(sentence), why + " A reader cannot find this work in the reference list."));
                }
        return evidence;
    }

    internal static List<(CheckEvidence Evidence, string Outcome)> RealityEvidence(PaperCheckInput input)
    {
        var found = new List<(CheckEvidence, string)>();
        foreach (var r in input.References.Where(r => r.Reality != null).OrderBy(r => r.Number))
        {
            var entry = r.Reality!;
            string number = RefList(new[] { r.Number });
            if (entry.Status == RealityStatus.Mismatch)
                found.Add((new("References", "", number, ReferenceRealityText.Note(new ReferenceRealityFile { References = { entry } }, entry.PaperId) ?? ""),
                    ReferenceRealityText.Serious(entry) ? CheckOutcome.Fault : CheckOutcome.Note));
            else if (entry.Status == RealityStatus.NotFound)
                found.Add((new("References", "", number, ReferenceRealityText.Note(new ReferenceRealityFile { References = { entry } }, entry.PaperId) ?? ""), CheckOutcome.Note));
            else if (entry.Status == RealityStatus.NotChecked)
                found.Add((new("References", "", number, $"Not checked against a registry: {entry.Reason}."), CheckOutcome.Note));
        }
        return found;
    }

    internal static string RealitySummary(PaperCheckInput input)
    {
        var checkedRefs = input.References.Where(r => r.Reality != null).ToList();
        if (checkedRefs.Count == 0) return "";
        int confirmed = checkedRefs.Count(r => r.Reality!.Status == RealityStatus.Confirmed);
        return $"; {confirmed} of {Plural(checkedRefs.Count, "entry", "entries")} confirmed against Crossref, OpenAlex or arXiv";
    }
}
