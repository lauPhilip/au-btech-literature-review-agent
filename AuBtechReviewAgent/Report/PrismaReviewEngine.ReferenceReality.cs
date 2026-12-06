using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The reference reality check of a systematic review (ReferenceRealityCheck.cs): right after the enrichment, each
// included study's finished reference is compared with its record at Crossref, OpenAlex or arXiv, and the verdicts are
// saved in reference-reality.json. A reference is never changed; a mismatch or a missing record is noted under its title
// in Table A.1 (ReferenceRealityText.Note) and in the self-check. It uses the enrichment's fetch, so a run with fake
// sources checks nothing unless a test sets ReferenceLookup. A failure leaves the references as they are and the run
// goes on.
public partial class PrismaReviewEngine
{
    private async Task<ReferenceRealityFile?> CheckReferenceRealityAsync(RunContext ctx)
    {
        if (ReferenceLookup == null && SourceFactory != null) return null;
        var included = ctx.State.Phases.Screening.Where(p => p.Decision.Equals("Included", StringComparison.OrdinalIgnoreCase)).ToList();
        if (included.Count == 0) return null;
        try
        {
            var check = await ReferenceRealityCheck.CheckAsync(included, ctx.Workspace, ReferenceLookup ?? DefaultReferenceLookup,
                url => OpenSourceHttp.WithMailto(url, OpenSources.ContactEmail), OpenAlexCredentials);
            await File.WriteAllTextAsync(Path.Join(ctx.Workspace, ReferenceRealityFile.FileName),
                JsonSerializer.Serialize(check, new JsonSerializerOptions { WriteIndented = true }));
            return check;
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException)
        {
            _log.LogWarning("Run {RunId}: reference check failed: {Message}", ctx.RunId, SanitizeLogMessage(ex.Message));
            return null;
        }
    }

    private string OpenAlexCredentials(string url)
    {
        string withMail = OpenSourceHttp.WithMailto(url, OpenSources.ContactEmail);
        return string.IsNullOrWhiteSpace(OpenSources.OpenAlexApiKey) ? withMail
            : withMail + (withMail.Contains('?') ? "&" : "?") + "api_key=" + Uri.EscapeDataString(OpenSources.OpenAlexApiKey.Trim());
    }
}
