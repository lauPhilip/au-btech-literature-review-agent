using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AuBtechReviewAgent;

// What the paper says about the reference reality check, written in code from reference-reality.json (AGENTS.md rules
// 2 and 3): the methods sentence, which says how many references were confirmed and where, and the note under a study's
// title in Table A.1 and on the page for a reference that differs from its record or was not found. The note names the
// differing fields and the registry's value, so a reader can see the doubt; the reference itself is left as the source
// gave it. A reference whose check failed is never counted as confirmed or as not found.
public static class ReferenceRealityText
{
    public static ReferenceRealityFile? Load(string runFolder)
    {
        string path = Path.Join(runFolder, ReferenceRealityFile.FileName);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<ReferenceRealityFile>(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    public static string Sentence(ReferenceRealityFile? check)
    {
        var refs = check?.References ?? new();
        if (refs.Count == 0) return "";
        int confirmed = Count(refs, RealityStatus.Confirmed), mismatch = Count(refs, RealityStatus.Mismatch),
            notFound = Count(refs, RealityStatus.NotFound), notChecked = Count(refs, RealityStatus.NotChecked);
        var services = new[] { ReferenceAnswers.Crossref, ReferenceAnswers.OpenAlex, ReferenceAnswers.Arxiv }
            .Where(s => refs.Any(r => r.Lookups.Any(l => l.Service == s))).ToList();
        string where = services.Count == 0 ? "a bibliographic registry" : Join(services, "or");
        string all = refs.Count == 1 ? "the one reference" : $"each of the {refs.Count} references";
        var outcome = new List<string>
        {
            confirmed == refs.Count ? (refs.Count == 1 ? "it was confirmed" : "all were confirmed")
                : $"{confirmed} {(confirmed == 1 ? "was" : "were")} confirmed",
        };
        if (mismatch > 0) outcome.Add($"{mismatch} differed from {(mismatch == 1 ? "its record" : "their records")} and {(mismatch == 1 ? "is" : "are")} marked under {(mismatch == 1 ? "its title" : "their titles")} in Table A.1, without being changed");
        if (notFound > 0) outcome.Add($"{notFound} {(notFound == 1 ? "was" : "were")} not found and {(notFound == 1 ? "is" : "are")} marked the same way");
        if (notChecked > 0) outcome.Add($"{notChecked} could not be checked because the service did not answer");
        return $"After the references were completed, {all} was checked in code against {where}: by its DOI, its arXiv number, or else its title, " +
            $"comparing the title, the first author's family name and the year. Of them, {Join(outcome, "and")}. " +
            $"No language model was involved, and every lookup and verdict is listed in {ReferenceRealityFile.FileName}.";
    }

    public static string? Note(ReferenceRealityFile? check, string paperId)
    {
        var entry = check?.References.FirstOrDefault(r => r.PaperId == paperId);
        if (entry == null) return null;
        if (entry.Status == RealityStatus.NotFound)
            return $"Reference not confirmed: no record of this work was found at {Join(entry.Lookups.Select(l => l.Service).Distinct().ToList(), "or")}.";
        if (entry.Status != RealityStatus.Mismatch) return null;
        return $"Reference differs from {entry.Service}'s record: " +
            string.Join("; ", entry.Differences.Select(d => d.Field switch
            {
                "title" => $"the title there is \"{d.Registry}\"",
                ReferenceRealityCheck.RepeatedAuthor => $"the reference names {d.Reference} twice",
                _ => $"the {d.Field} there is {d.Registry}",
            })) + ".";
    }

    public static bool Serious(ReferenceRealityEntry entry) =>
        entry.Status == RealityStatus.Mismatch && entry.Differences.Any(d => d.Field != "year");

    private static int Count(List<ReferenceRealityEntry> refs, string status) => refs.Count(r => r.Status == status);

    private static string Join(IReadOnlyList<string> items, string word) => items.Count switch
    {
        0 => "",
        1 => items[0],
        2 => $"{items[0]} {word} {items[1]}",
        _ => string.Join(", ", items.Take(items.Count - 1)) + $" {word} " + items[^1],
    };
}
