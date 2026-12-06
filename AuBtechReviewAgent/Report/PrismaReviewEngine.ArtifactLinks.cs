using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The artifact after the citation check: its checked (or repaired) texts are put back and what the repair deleted is
// dropped, then each remaining link is checked against the studies both of its boxes cite (issue #571),
// artifact-links.json is written and the diagram is drawn. The links are checked after the boxes, so a link is judged
// on the boxes as the reader sees them. A link that could not be checked is not a finding: when the check fails, every
// link is drawn as the review's reading. A concept map with too few linked boxes is then shown as a list (ArtifactMap).
public partial class PrismaReviewEngine
{
    private async Task FinishArtifactAsync(ReportRun run, IReadOnlyDictionary<string, string> textOf)
    {
        var artifact = run.Artifact;
        if (artifact is not { Error: null }) return;
        artifact.PinFields();
        foreach (var (field, _) in artifact.CitableTexts().ToList()) artifact.SetText(field, textOf[field]);
        artifact.Compact();
        try
        {
            var verifiedFindings = (run.State.Extractions ?? new List<StudyExtraction>())
                .ToDictionary(e => e.ReferenceNumber, e => (IReadOnlyList<string>)ThematicSynthesis.VerifiedFindings(e).Select(f => f.Finding.Quote).ToList());
            List<ArtifactLinkCheck> decisions;
            using (LlmStage.Begin("citation-check"))
                decisions = await ArtifactLinks.CheckAsync(run.Chat, artifact, run.Papers, verifiedFindings, Llm.ParallelismFor("citation-check"));
            await ArtifactLinks.WriteAsync(GetWorkspaceFolderPath(run.SessionId), decisions);
        }
        catch (Exception ex)
        {
            foreach (var edge in artifact.Edges) edge.Check = ArtifactLinks.Reading;
            _log.LogWarning("Run {RunId}: the artifact's links could not be checked: {Message}", run.SessionId, SanitizeLogMessage(ex.Message));
        }
        ArtifactLinks.TidyLabels(artifact);
        ArtifactMap.Finish(artifact);
        artifact.Mermaid = ArtifactBuilder.ToMermaid(artifact);
    }
}
