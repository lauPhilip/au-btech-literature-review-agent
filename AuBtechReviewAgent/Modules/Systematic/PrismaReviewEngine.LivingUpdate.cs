using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AuBtechReviewAgent;

// A living review update (decision 0029, step L4): a living run whose folder holds an accepted parent (LivingParent,
// in parent/) searches again and decides only what is new. The search asks the sources from the year the previous
// version searched, because a database's relevance ranking would otherwise fill the cap with records already seen; the
// protocol's own years still decide eligibility. A record that an earlier version screened (same identifier, DOI or
// normalised title) is removed before screening with the reason "Screened in an earlier version" and does not use up
// the cap. After this update's screening, the earlier versions' screening decisions are carried over unchanged, marked
// with the origin "earlier version", and their included studies join the new ones for full text, extraction and
// writing: an earlier study's PDF is taken from the parent's archive, where it came from is kept as the earlier version
// recorded it, and its extraction, whose every value already has a verified quote, is reused with its new reference
// number. The counts of this update (Stats) cover only its own records; the carried studies are counted in
// LivingUpdate. A parent folder whose ledger cannot be read stops the run before any model call. After the retraction
// check, an update that included no new study, found no carried study retracted and kept the method (LivingMethodText,
// and the same model) is a quiet update (step L5): it takes the next minor version, and no full text is fetched and no
// paper is written, because the protocol plans a short note in its place.
public partial class PrismaReviewEngine
{
    public const string OriginEarlierVersion = "earlier version";

    private sealed class EarlierVersion
    {
        public required ReviewState Ledger { get; init; }
        public required string Folder { get; init; }
        public required LivingChain Chain { get; init; }
        public string? Problem { get; init; }
        public HashSet<string> Ids { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Dois { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Titles { get; } = new(StringComparer.OrdinalIgnoreCase);

        public int FromYear => (Ledger.Stats.RunStartedUtc ?? Ledger.Timestamp).Year;

        public bool Screened(AcademicPaper paper) =>
            Ids.Contains(paper.Id) || Doi.Normalize(paper.Doi) is { } doi && Dois.Contains(doi)
            || PaperTitle.Normalize(paper.Title) is { Length: > 0 } title && Titles.Contains(title);
    }

    private static EarlierVersion? LoadEarlierVersion(string workspace, ReviewRequest request)
    {
        string folder = Path.Join(workspace, LivingParent.Folder);
        if (!LivingProfile.Applies(request) || !Directory.Exists(folder)) return null;
        var ledger = ReadEarlierLedger(folder);
        var chain = LivingChain.Read(workspace);
        if (ledger == null || chain == null || chain.Versions.Count == 0)
            return new EarlierVersion { Ledger = new ReviewState(), Folder = folder, Chain = LivingChain.Empty, Problem = "The previous version of this living review could not be read." };
        var earlier = new EarlierVersion { Ledger = ledger, Folder = folder, Chain = chain };
        foreach (var log in ledger.Phases.Screening)
        {
            earlier.Ids.Add(log.PaperId);
            if (Doi.Normalize(log.Doi) is { } doi) earlier.Dois.Add(doi);
            if (PaperTitle.Normalize(log.Title) is { Length: > 0 } title) earlier.Titles.Add(title);
        }
        return earlier;
    }

    private static ReviewState? ReadEarlierLedger(string folder)
    {
        try
        {
            return JsonSerializer.Deserialize<ReviewState>(File.ReadAllText(Path.Join(folder, RunManifest.LedgerFile)));
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private static void BeginUpdate(RunContext ctx)
    {
        if (ctx.Earlier is not { } earlier) return;
        if (earlier.Problem != null) throw new InvalidOperationException(earlier.Problem);
        var parent = earlier.Chain.Versions[^1];
        ctx.State.LivingUpdate = new LivingUpdateRecord
        {
            ParentRunId = parent.RunId,
            ParentVersion = parent.Version,
            Version = LivingVersion.Next(parent.Version, quiet: false),
            SearchedFromYear = SearchYearsFor(earlier, ctx.State.YearFrom, ctx.State.YearTo).From,
        };
    }

    private bool QuietUpdate(RunContext ctx)
    {
        if (ctx.Earlier is not { } earlier || ctx.State.LivingUpdate is not { } update) return false;
        var screening = ctx.State.Phases.Screening;
        bool added = screening.Any(l => l.Origin != OriginEarlierVersion && l.Decision == "Included");
        bool retracted = screening.Count(l => l.Origin == OriginEarlierVersion && l.Decision == "Included") < update.CarriedIncluded;
        bool methodChanged = LivingMethodText.Rows(earlier.Ledger, ctx.State).Any(r => r.Changed)
            || earlier.Ledger.RunSettings?.Model is { Length: > 0 } model && model != Llm.Model;
        if (added || retracted || methodChanged) return false;
        update.Quiet = true;
        update.Version = LivingVersion.Next(update.ParentVersion, quiet: true);
        return true;
    }

    private static SearchYears SearchYearsFor(EarlierVersion? earlier, int yearFrom, int yearTo) =>
        earlier == null ? new SearchYears(yearFrom, yearTo) : new SearchYears(Math.Max(yearFrom, earlier.FromYear), yearTo == 0 ? DateTime.UtcNow.Year : yearTo);

    private static bool ScreenedEarlier(RunContext ctx, AcademicPaper candidate, Func<string, RemovedRecord> removed)
    {
        if (ctx.Earlier?.Screened(candidate) != true) return false;
        ctx.State.LivingUpdate!.ScreenedEarlier++;
        ctx.State.RemovedBeforeScreening.Add(removed(RemovedRecord.ScreenedEarlier));
        return true;
    }

    private void CarryEarlierStudies(RunContext ctx)
    {
        if (ctx.Earlier is not { } earlier) return;
        var update = ctx.State.LivingUpdate!;
        foreach (var log in earlier.Ledger.Phases.Screening.Where(l => !ctx.State.Phases.Screening.Any(n => n.PaperId == l.PaperId)))
        {
            ctx.State.Phases.Screening.Add(log with { Origin = OriginEarlierVersion });
            update.CarriedRecords++;
            if (log.Decision != "Included") continue;
            update.CarriedIncluded++;
            var paper = new AcademicPaper(log.PaperId, log.Title, log.Abstract ?? "", log.Year > 0 ? log.Year.ToString(System.Globalization.CultureInfo.InvariantCulture) : "",
                log.Authors ?? new List<string>(), log.VenueName, log.Doi, log.Url);
            ctx.Papers[paper.Id] = paper;
            CopyEarlierSourceText(earlier, ctx.Workspace, paper);
        }
    }

    private static void CopyEarlierSourceText(EarlierVersion earlier, string workspace, AcademicPaper paper)
    {
        foreach (string name in new[] { FullTextFile.PdfName(paper), FullTextFile.RecordName(paper) })
        {
            string from = Path.Join(earlier.Folder, RunArchive.SourceTextsFolder, name), to = Path.Join(workspace, name);
            if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to);
        }
    }

    private static bool CarriedFromEarlier(RunContext ctx, string paperId) =>
        ctx.Earlier != null && ctx.State.Phases.Screening.Any(l => l.PaperId == paperId && l.Origin == OriginEarlierVersion);

    private static void KeepEarlierFullTextSource(RunContext ctx, string paperId)
    {
        if (ctx.Earlier is not { } earlier || !CarriedFromEarlier(ctx, paperId)) return;
        if (earlier.Ledger.FullTextSources.TryGetValue(paperId, out var source)) ctx.State.FullTextSources[paperId] = source;
        if (earlier.Ledger.FullTextUrls.TryGetValue(paperId, out var url) && WebAddress.IsHttp(url)) ctx.State.FullTextUrls[paperId] = url;
    }

    private static StudyExtraction? EarlierExtraction(RunContext ctx, ReferencedPaper paper)
    {
        if (ctx.Earlier is not { } earlier || !CarriedFromEarlier(ctx, paper.PaperId)) return null;
        var found = earlier.Ledger.Extractions.FirstOrDefault(e => e.PaperId == paper.PaperId);
        if (found == null) return null;
        var copy = JsonSerializer.Deserialize<StudyExtraction>(JsonSerializer.Serialize(found))!;
        copy.ReferenceNumber = paper.ReferenceNumber;
        return copy;
    }
}
