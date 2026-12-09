using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

#pragma warning disable SKEXP0070
using Microsoft.SemanticKernel.Connectors.MistralAI;

namespace AuBtechReviewAgent;

// The synthesis stage of the systematic review: full texts, extraction and appraisal, the outline, the cited sections,
// the peer review and the report. Full texts are downloaded and chunked a few at a time (by default from arXiv, the
// source's open-access link, then Unpaywall; tests replace the download through a hook), and where each text came from,
// or why there is none, is written to the ledger. A cancelled run stops at once (#588) instead of finishing every
// download, and the live line names the paper waited for, built in code. Text a reader never sees, including letters a
// PDF hides (#534), is taken out before anything reads it, and what was removed is on file (#369).
//
// Extraction and MMAT appraisal run for every included study, a few at a time, and go to extraction.json and the
// ledger; each value carries a quote checked against the paper's text. A living update reuses an earlier version's
// extraction and full-text source for a study it carries over, and counts only its own full texts (decision 0029). With research questions the extraction looks for
// what answers them (#430), and an identical earlier extraction is reused. Gaps in the references are filled before
// they are numbered, since a fuller author list can change the order, and that one ordering numbers the list shown to
// the model, its [n] markers, the extraction table and the LaTeX bibliography. The outline takes about two excerpts per
// study (at least 40, at most 120). Venue type, name and year come from the source metadata, with older runs parsed
// from the citation string; the quartile comes only from an exact Scimago title match, and no conference rating is
// claimed, since no ranking source is wired in. The thematic synthesis never throws: it returns a result that names why
// it failed, so it can run beside other steps.
public partial class PrismaReviewEngine
{
    public Func<AcademicPaper, string, Task<FullTextResult>>? FullTextFetcher { get; init; }

    private async Task RetrieveFullTextsAsync(RunContext ctx)
    {
        var included = ctx.State.Phases.Screening
            .Where(l => l.Decision == "Included" && ctx.Papers.ContainsKey(l.PaperId))
            .Select(l => ctx.Papers[l.PaperId])
            .ToList();

        using var throttle = new SemaphoreSlim(4);
        var downloads = included.Select(async paper =>
        {
            await throttle.WaitAsync(ctx.Stop);
            try
            {
                return FullTextFetcher != null
                    ? await FullTextFetcher(paper, ctx.Workspace)
                    : await FullTextDownloader.IngestAndChunkPaperAsync(paper, ctx.Workspace, OpenSources.ContactEmail, ctx.Stop);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ctx.Stop.IsCancellationRequested)
            {
                return new FullTextResult(Array.Empty<DocumentChunk>(), $"none (download failed: {LogText.Sanitize(ex.Message)})", null);
            }
            finally { throttle.Release(); }
        }).ToList();

        ReportProgress(ctx.RunId, ctx.State, RunProgress.FullText, 0, $"Fetching open-access full texts of {included.Count} studies");
        for (int i = 0; i < included.Count; i++)
        {
            ReportProgress(ctx.RunId, ctx.State, RunProgress.FullText, (double)i / included.Count, Of(i, included.Count, "papers"),
                LiveActivity.ShortCite(included[i].Authors, included[i].PublishedDate, included[i].Title));
            var result = await downloads[i].WaitAsync(ctx.Stop);
            ReportProgress(ctx.RunId, ctx.State, RunProgress.FullText, (double)(i + 1) / included.Count, Of(i + 1, included.Count, "papers"));
            var (chunks, removed, hidden) = HiddenText.CleanChunks(result.Chunks);
            if (result.HiddenParts > 0)
                (removed, hidden) = (HiddenTextRemoved.Of(removed?.InvisibleCharacters ?? 0, result.HiddenParts), hidden + result.Hidden);
            ctx.Chunks[included[i].Id] = chunks;
            ctx.State.FullTextSources[included[i].Id] = result.Source;
            if (WebAddress.IsHttp(result.Url)) ctx.State.FullTextUrls[included[i].Id] = result.Url!;
            KeepEarlierFullTextSource(ctx, included[i].Id);
            if (result.Chunks.Count > 0 && !CarriedFromEarlier(ctx, included[i].Id)) ctx.State.Stats.FullTextRetrieved++;
            ctx.State.FullTextFlags?.RemoveAll(f => f.PaperId == included[i].Id);
            var flags = HiddenText.Flags(string.Join("\n", chunks.Select(c => c.Text)), hidden);
            if (flags != null || removed != null)
                (ctx.State.FullTextFlags ??= new()).Add(new SourceTextFlags(included[i].Id, included[i].Title, flags ?? new(), removed, PromptSafety.ScanVersion));
        }
        await PublishAsync(ctx);
    }

    private async Task ExtractStudiesAsync(RunContext ctx, IReadOnlyList<ReferencedPaper> papers)
    {
        using var throttle = new SemaphoreSlim(Math.Max(1, Llm.QualityParallelism));
        int extracted = 0;
        ReportProgress(ctx.RunId, ctx.State, RunProgress.Extraction, 0, $"Extracting and appraising {papers.Count} studies");
        var focus = new ExtractionFocus(ctx.State.ResearchQuestions, ctx.Request.Objective, Cache, Llm.ModelFor("extraction"),
            StudyExtractor.CleanFields(ctx.Request.ExtractionFields));
        var work = papers.Select(async p =>
        {
            await throttle.WaitAsync(ctx.Stop);
            try
            {
                StudyExtraction result;
                using (LlmStage.Begin("extraction"))
                    result = EarlierExtraction(ctx, p) ?? await StudyExtractor.ExtractAsync(ctx.Chat, p, focus: focus);
                int n = Interlocked.Increment(ref extracted);
                ReportProgress(ctx.RunId, ctx.State, RunProgress.Extraction, (double)n / papers.Count, Of(n, papers.Count, "studies"));
                return result;
            }
            finally { throttle.Release(); }
        }).ToList();
        ctx.State.Extractions = (await Task.WhenAll(work)).OrderBy(e => e.ReferenceNumber).ToList();
        SummaryAgainstExtraction.Apply(ctx.State.SynthesizedRecords, ctx.State.Extractions, papers.ToDictionary(p => p.ReferenceNumber, p => p.Abstract));
        try
        {
            await File.WriteAllTextAsync(Path.Join(ctx.Workspace, "extraction.json"),
                JsonSerializer.Serialize(ctx.State.Extractions, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { _log.LogWarning("Run {RunId}: extraction.json not written: {Message}", ctx.RunId, ex.Message); }
        await SaveStateAsync(ctx.RunId, ctx.State);
    }

    private async Task SynthesizeAsync(RunContext ctx)
    {
        var reviewState = ctx.State;
        var request = ctx.Request;

        await EnrichReferencesAsync(ctx);
        var reality = await CheckReferenceRealityAsync(ctx);

        var includedPapers = reviewState.Phases.Screening
            .Where(p => p.Decision.Equals("Included", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.ApaCitation ?? "", ApaCitationBuilder.ReferenceOrder)
            .ThenBy(p => p.PaperId, StringComparer.Ordinal)
            .ToList();

        reviewState.SynthesizedRecords.Clear();
        var referencedPapers = new List<ReferencedPaper>();
        for (int i = 0; i < includedPapers.Count; i++)
        {
            var log = includedPapers[i];
            var row = BuildRecord(log, i + 1);
            row.IntegrityNote = string.Join(" ", new[] { RetractionCheckText.Note(reviewState.RetractionCheck, log.PaperId), ReferenceRealityText.Note(reality, log.PaperId) }
                .Where(n => n != null)) is { Length: > 0 } note ? note : null;
            reviewState.SynthesizedRecords.Add(row);

            ctx.Papers.TryGetValue(log.PaperId, out var paper);
            ctx.Chunks.TryGetValue(log.PaperId, out var chunks);
            referencedPapers.Add(new ReferencedPaper(i + 1, log.PaperId, log.Title,
                paper?.Abstract ?? log.Abstract ?? "", (IReadOnlyList<DocumentChunk>?)chunks ?? Array.Empty<DocumentChunk>()));
        }
        await SaveStateAsync(ctx.RunId, reviewState);

        await ExtractStudiesAsync(ctx, referencedPapers);

        var sbReferences = new StringBuilder();
        for (int i = 0; i < includedPapers.Count; i++)
        {
            sbReferences.AppendLine($"[{i + 1}] - {includedPapers[i].ApaCitation}");
        }

        string groundedContext = GroundingContextBuilder.Build(referencedPapers, $"{request.Query} {request.Objective}",
            Math.Clamp(2 * referencedPapers.Count, 40, 120));

        await GeneratePrismaChecklistReportWithRAGAsync(ctx.RunId, ctx.Chat, request.Query, request.Objective,
            inc: request.Inclusion, exc: request.Exclusion, groundedContext, sbReferences.ToString(), reviewState,
            reviewState.SearchPerspectives, referenceCount: includedPapers.Count, referencedPapers);
    }

    private static IncludedPaperMetricRow BuildRecord(ScreeningLog log, int referenceNumber)
    {
        string venue = !string.IsNullOrEmpty(log.VenueType) ? log.VenueType : ClassifyVenueFromCitation(log.ApaCitation);
        int parsedYear = log.Year > 0 ? log.Year : ExtractYearFromCitation(log.ApaCitation);

        var (cleanCategory, platformFull) = PaperSource.Of(log.PaperId);

        string quartile = "N/A";
        if (venue is "Journals" or "Transactions" && !string.IsNullOrWhiteSpace(log.VenueName))
        {
            quartile = JournalRankingMatcher.LookupQuartile(log.VenueName, parsedYear, log.Details?.Issns);
        }

        return new IncludedPaperMetricRow
        {
            Title = log.Title,
            Summary = log.BriefSummary,
            ApaCitation = log.ApaCitation ?? "",
            SourcePlatform = platformFull,
            Year = parsedYear,
            VenueType = venue,
            InclusionRationale = log.HumanReviewed && log.ModelDecision != null
                ? $"Included by the human reviewer (model decision: {log.ModelDecision}).{(log.HumanNote != null ? " Note: " + log.HumanNote : "")}"
                : InclusionRationaleText.For(log.Reasoning),
            Category = cleanCategory,
            Quartile = quartile,
            ConferenceRating = "N/A",
            ReferenceNumber = referenceNumber,
            PaperId = log.PaperId,
            Authors = log.Authors ?? new List<string>(),
            VenueName = log.VenueName,
            Doi = log.Doi,
            Url = log.Url,
            Details = log.Details,
            Origin = log.Origin is OriginCitations or OriginSeedChaining ? log.Origin : null,
        };
    }

    private async Task<ThematicResult> ThematicOrFallbackAsync(Guid sessionId, IChatCompletionService chat, string query, string explicitObjective,
        ReviewState finalState, IReadOnlyList<ReferencedPaper> papers, int referenceCount)
    {
        try
        {
            return await RunThematicSynthesisAsync(sessionId, chat, query, explicitObjective, finalState, papers, referenceCount);
        }
        catch (Exception ex)
        {
            _log.LogWarning("Thematic synthesis failed, falling back to the single-pass synthesis: {Message}", LogText.Sanitize(ex.Message));
            return new ThematicResult { Codebook = new ThematicCodebook { FallbackReason = $"the thematic synthesis failed ({LogText.Sanitize(ex.Message)})" } };
        }
    }
}
