using System;

namespace AuBtechReviewAgent;

// Giving a run back when it ends early. A run that failed before it made any model call cost nothing and is given back;
// one that failed after the model was called stays counted, so a run that is made to fail late cannot be repeated for
// free (fail closed). The model calls are read from the run's ledger. A run its owner cancelled (RunCancelledException)
// is given back once per address and tier per UTC day (issue #233), so cancelling a run just before it finishes and
// starting it again cannot turn one free run into many.
public partial class RunQuotaService
{
    private const string CancelledPrefix = "cancelled:";

    public bool RefundCancelled(QuotaLease lease)
    {
        lock (_gate)
        {
            DateTime now = _utcNow();
            string marker = CancelledPrefix + lease.Bucket;
            if (Count(marker, now.Date.AddTicks(-1)) > 0) return false;
            Remove(lease.Bucket, lease.ReservedAtUtc);
            if (lease.CountsTowardsGlobal) Remove(GlobalFreeBucket, lease.ReservedAtUtc);
            Add(marker, now);
            Save();
            return true;
        }
    }

    public bool GiveBackAfter(QuotaLease lease, Exception ended, int modelCalls)
    {
        if (ended is RunCancelledException) return RefundCancelled(lease);
        if (modelCalls > 0) return false;
        Refund(lease);
        return true;
    }
}
