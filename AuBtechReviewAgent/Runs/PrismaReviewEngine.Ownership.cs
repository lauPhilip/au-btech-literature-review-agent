using System;

namespace AuBtechReviewAgent;

// Who may change a run. The edit keys live in RunStore, which every kind of review shares; these members pass through
// to it so existing callers keep working. A run with an owner record can only be changed with its edit key, which only
// the browser that started it keeps, and the example run from Runs:DemoRunId can be changed by nobody.
public partial class PrismaReviewEngine
{
    public const string OwnerFile = RunStore.OwnerFile;

    public string ClaimRun(Guid runId) => Store.ClaimRun(runId);

    public bool CanEdit(Guid runId, string? editKey) => Store.CanEdit(runId, editKey);

    public Guid? DemoRunId => Store.DemoRunId;

    public bool IsDemoRun(Guid runId) => Store.IsDemoRun(runId);

    public bool HasOwner(Guid runId) => Store.HasOwner(runId);
}
