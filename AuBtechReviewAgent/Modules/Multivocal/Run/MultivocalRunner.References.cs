using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The reference enrichment of the formal pool, after the extraction and before the references are written: the
// extracted academic sources' references are completed by MultivocalReferenceEnrichment from Crossref, OpenAlex and
// arXiv. The polite-pool contact e-mail and the OpenAlex key are never written to its file. Without a fetcher (as in
// the tests unless a test sets one), or when the enrichment fails, the formal references stay as the databases gave
// them and the run goes on, as in the systematic review.
public sealed partial class MultivocalRunner
{
    public Func<string, Task<string>>? ReferenceLookup { get; init; }

    public OpenSourcesOptions ReferenceContact { get; init; } = new();

    private async Task EnrichReferencesAsync(Guid runId)
    {
        if (ReferenceLookup == null) return;
        var ledger = _searcher.LoadLedger(runId);
        var extraction = _extractor.Load(runId);
        if (ledger?.HasFormalPool != true || extraction == null) return;
        try
        {
            await MultivocalReferenceEnrichment.RunAsync(_runs.FolderOf(runId), ledger, extraction, ReferenceLookup,
                ReferenceContact.ContactEmail, ReferenceContact.OpenAlexApiKey);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or JsonException)
        {
            _log.LogWarning("Multivocal run {RunId}: reference enrichment failed: {Message}", runId, ex.Message.Replace('\r', ' ').Replace('\n', ' '));
        }
    }
}
