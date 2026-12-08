using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The search for earlier reviews (issue #1025). A systematic run used to look only for primary studies, so its
// introduction could cite nothing but its own included studies and could not say what earlier reviews found or what gap
// this review fills (PRISMA 2020 item 3: the rationale "in the context of existing knowledge"). Before screening, the run
// asks the citation index (OpenAlex, type:review) for at most Limit reviews on the topic, published up to the run's last
// year. Each record with an abstract is screened by the screening model with the subject check of the screening
// (SubjectCheck): is this record about the review's subject? Code keeps only a "yes", so an earlier review is background
// on the same subject, never a guess. A record with no abstract is not screened: a claim about it could not rest on a
// quote. The earlier reviews are background, not evidence: they never enter the PRISMA flow, the included-study counts or
// the synthesis. The index's raw answer is saved in SourceResponses/ with its SHA-256, and every record, kept or not, with
// the screener's answer or the reason it was not screened, in prior-reviews.json. A failed search or call is on file and
// never stops the run; an index with no search for reviews (a test's fake) writes no file at all.
public sealed record PriorReviewHits(List<AcademicPaper> Papers, string Raw);

public sealed class PriorReview
{
    public string PaperId { get; set; } = "";
    public string Title { get; set; } = "";
    public List<string> Authors { get; set; } = new();
    public int Year { get; set; }
    public string Venue { get; set; } = "";
    public string? Doi { get; set; }
    public string? Url { get; set; }
    public string Abstract { get; set; } = "";
    public string? RecordSubject { get; set; }
    public string? OnSubject { get; set; }
    public bool Kept { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class PriorReviewFile
{
    public const string FileName = "prior-reviews.json";
    public string Index { get; set; } = "";
    public string Query { get; set; } = "";
    public string Searched { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RawResponseFile { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RawResponseSha256 { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Error { get; set; }
    public List<PriorReview> Records { get; set; } = new();
    [JsonIgnore]
    public IReadOnlyList<PriorReview> Kept => Records.Where(r => r.Kept).ToList();
}

public static class PriorReviewSearch
{
    public const int Limit = 15;
    public const int Parallelism = 4;
    public const string Stage = "prior-reviews";
    public const string RawFile = "openalex-prior-reviews.json";

    public sealed class Answer
    {
        public string? RecordSubject { get; set; }
        public string? OnSubject { get; set; }
    }

    public static string Prompt(AcademicPaper paper, string reviewSubject)
    {
        string record = $"""
            - Title: {paper.Title}
            - Abstract: {paper.Abstract}
            """;
        return $$"""
            This record is a review of other studies. Decide whether it reviews the same subject as a new review that is being planned; it would be cited as an earlier review in the new review's introduction.

            {{PromptSafety.ReviewerInputNotice}}

            {{PromptSafety.DataOnlyNotice}}

            RECORD:
            {{PromptSafety.Wrap(record, "earlier review title and abstract")}}

            {{SubjectCheck.Procedure(reviewSubject)}}
            Respond ONLY with a valid minified JSON object: {"recordSubject":"what the record itself is about, in a few words","onSubject":"yes, no or unclear"}
            """;
    }

    public static string? Problem(Answer a) =>
        !LlmJson.OneOf(a.OnSubject?.Trim().ToLowerInvariant(), SubjectCheck.Yes, SubjectCheck.No, SubjectCheck.Unclear) ? "onSubject must be \"yes\", \"no\" or \"unclear\"."
        : string.IsNullOrWhiteSpace(a.RecordSubject) ? "recordSubject must say in a few words what the record itself is about." : null;

    public static async Task<PriorReviewFile?> RunAsync(IChatCompletionService chat, ICitationGraph index, string query, IReadOnlyList<string>? questions,
        int toYear, string workspace)
    {
        var file = new PriorReviewFile { Index = index.SourceName, Query = query, Searched = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC") };
        PriorReviewHits? hits;
        try { hits = await index.FindReviewsAsync(query, Limit, toYear); }
        catch (Exception ex) when (ex is not OperationCanceledException) { file.Error = $"The search failed: {LogText.Sanitize(ex.Message)}"; return Save(file, workspace); }
        if (hits == null) return null;
        SaveRaw(file, hits.Raw, workspace);

        string subject = SubjectCheck.ReviewSubject(questions, query);
        using var throttle = new SemaphoreSlim(Parallelism);
        file.Records = (await Task.WhenAll(hits.Papers.Take(Limit).Select(async paper =>
        {
            var record = RecordOf(paper);
            if (record.Abstract.Length == 0) { record.Reason = "not screened: the record has no abstract to quote"; return record; }
            await throttle.WaitAsync();
            try
            {
                Answer answer;
                using (LlmStage.Begin(Stage))
                    answer = await LlmJson.GetAsync<Answer>(chat, Prompt(paper, subject), LlmJson.JsonMode(0.0), Problem);
                record.RecordSubject = answer.RecordSubject!.Trim();
                record.OnSubject = answer.OnSubject!.Trim().ToLowerInvariant();
                record.Kept = record.OnSubject == SubjectCheck.Yes;
                record.Reason = record.Kept ? "kept: a review of the same subject" : $"left out: the screener's subject answer was \"{record.OnSubject}\"";
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { record.Reason = $"not screened: the call failed ({LogText.Sanitize(ex.Message)})"; }
            finally { throttle.Release(); }
            return record;
        }))).ToList();
        return Save(file, workspace);
    }

    private static PriorReview RecordOf(AcademicPaper paper) => new()
    {
        PaperId = paper.Id,
        Title = paper.Title.Trim(),
        Authors = paper.Authors?.ToList() ?? new(),
        Year = int.TryParse(System.Text.RegularExpressions.Regex.Match(paper.PublishedDate ?? "", @"\d{4}").Value, out int y) ? y : 0,
        Venue = paper.JournalSource ?? "",
        Doi = Doi.Normalize(paper.Doi),
        Url = paper.Url,
        Abstract = PlaceholderAbstract.Clean(paper.Abstract).Trim(),
    };

    private static void SaveRaw(PriorReviewFile file, string raw, string workspace)
    {
        if (string.IsNullOrEmpty(raw)) return;
        try
        {
            string folder = Path.Join(workspace, RunArchive.RawResponsesFolder);
            Directory.CreateDirectory(folder);
            byte[] bytes = new UTF8Encoding(false).GetBytes(raw);
            File.WriteAllBytes(Path.Join(folder, RawFile), bytes);
            file.RawResponseFile = $"{RunArchive.RawResponsesFolder}/{RawFile}";
            file.RawResponseSha256 = RunManifest.Sha256(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { file.Error = $"The raw answer was not saved: {ex.Message}"; }
    }

    private static PriorReviewFile Save(PriorReviewFile file, string workspace)
    {
        try { File.WriteAllText(Path.Join(workspace, PriorReviewFile.FileName), JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { file.Error ??= $"{PriorReviewFile.FileName} was not saved: {ex.Message}"; }
        return file;
    }
}
