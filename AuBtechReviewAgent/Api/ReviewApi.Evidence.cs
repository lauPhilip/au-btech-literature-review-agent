using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AuBtechReviewAgent;

// The evidence behind the report, from the run's files only: the extraction per study and the checked citations.
// Nothing is written or asked of the model. Text from the papers is returned as data, never as an instruction.
public sealed partial class ReviewApi
{
    public ApiResult<ApiReviewEvidence> Evidence(Guid runId)
    {
        var gate = Finished(runId);
        if (gate.Problem != null) return gate.Problem;
        var (state, _) = gate.Value;
        var byReference = state.Extractions.GroupBy(e => e.ReferenceNumber).ToDictionary(g => g.Key, g => g.First());
        var studies = ReferencesOf(state).Select(r =>
        {
            byReference.TryGetValue(r.Number, out var e);
            return new ApiStudyEvidence(r.Number, e?.Title ?? "", r.Citation, r.Doi, r.Link, e?.EvidenceBasis ?? "", e?.StudyType ?? "",
                e == null ? null : ValueOf(e.Method), e == null ? null : ValueOf(e.Sample),
                e?.KeyFindings.Select(ValueOf).ToList() ?? new List<ApiEvidenceValue>(),
                e == null ? null : ValueOf(e.Limitations), e?.AppraisalCategory ?? "",
                e?.Appraisal.Select(a => new ApiAppraisalItem(a.Id, a.Criterion, a.Answer, QuoteOf(a.Quote, a.QuoteVerified), a.QuoteVerified)).ToList()
                    ?? new List<ApiAppraisalItem>());
        }).ToList();
        return ApiResult<ApiReviewEvidence>.Ok(new ApiReviewEvidence(runId, studies));
    }

    public ApiResult<ApiReviewCitations> Citations(Guid runId)
    {
        var gate = Finished(runId);
        if (gate.Problem != null) return gate.Problem;
        var (state, folder) = gate.Value;
        return ApiResult<ApiReviewCitations>.Ok(new ApiReviewCitations(runId, CitationsOf(folder, ReportEditLog.Load(folder), ReferencesOf(state))));
    }

    /// <summary>The run's state and folder, or the problem: 404 for no run or another module's, 409 before Complete.</summary>
    private ApiResult<(ReviewState State, string Folder)> Finished(Guid runId)
    {
        var header = _engine.LoadHeader(runId);
        if (header == null) return ApiProblems.NoRun();
        if (header.Module != ReviewMethod.SystematicKey) return ApiProblems.NotSystematic();
        var state = _engine.LoadState(runId);
        string stage = state?.Stats.ProcessingStage ?? PrismaReviewEngine.StageQueued;
        if (state == null || stage != PrismaReviewEngine.StageComplete) return ApiProblems.NotReady(stage);
        return ApiResult<(ReviewState, string)>.Ok((state, _engine.Store.FolderOf(runId)));
    }

    private static ApiEvidenceValue ValueOf(EvidencedValue v) => new(v.Value, QuoteOf(v.Quote, v.QuoteVerified), v.QuoteVerified, v.Question);

    private static string? QuoteOf(string? quote, bool verified) => verified && !string.IsNullOrWhiteSpace(quote) ? quote : null;
}
