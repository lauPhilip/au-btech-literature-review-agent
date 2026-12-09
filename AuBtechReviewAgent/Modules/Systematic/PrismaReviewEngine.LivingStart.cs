using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Starting a living review update (decision 0029, step L6): the new run's folder is seeded with its parent before the
// run starts, so the update reads only checked files (LivingParent). From a run still on this server, the parent is the
// archive this server writes for that run, built in a temporary file because its source PDFs can be large, and listed
// as a living version as every living archive is; from an uploaded archive, it is that archive. A parent that is
// refused, or a review that has retired (LivingNoteText.Retires: the plan's quiet updates in a row reached, or its end
// date passed), seeds nothing, and the caller gives the run back before any model call (decision 0007). CheckParent
// runs the same checks without seeding, so the form can say at once whether an uploaded archive can be updated.
public partial class PrismaReviewEngine
{
    public const string RetiredProblem = "This living review has retired, as its plan says, so it is not updated again.";

    public async Task<LivingParentCheck> SeedUpdateAsync(Guid parentRun, Guid updateRun)
    {
        string temp = Path.Join(Path.GetTempPath(), $"living-parent-{updateRun:N}.zip");
        try
        {
            await using (var file = File.Create(temp))
            {
                if (LoadState(parentRun) is not { } ledger || !LivingProfile.IsLiving(ledger.Method) || ledger.CompletedUtc == null || !WriteWorkspaceArchive(parentRun, file))
                    return Refused("That run is not a finished living review on this server.");
            }
            await using var archive = File.OpenRead(temp);
            return await SeedUpdateAsync(archive, updateRun);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    public LivingParentCheck CheckParent(Stream archive)
    {
        var parent = LivingParent.Check(archive, LivingVersions);
        if (!parent.Accepted) return parent;
        if (LivingNoteText.Retires(parent.Ledger!) || LivingProfile.EndDateOf(parent.Ledger!.Living!) is { } end && end <= DateTime.UtcNow.Date)
            return parent with { Problems = new List<string> { RetiredProblem } };
        return parent;
    }

    public async Task<LivingParentCheck> SeedUpdateAsync(Stream archive, Guid updateRun)
    {
        var parent = CheckParent(archive);
        if (!parent.Accepted) return parent;
        string folder = GetWorkspaceFolderPath(updateRun);
        Directory.CreateDirectory(folder);
        await LivingParent.SeedAsync(archive, parent, folder);
        return parent;
    }

    private static LivingParentCheck Refused(string problem) => new(new List<string> { problem }, Guid.Empty, "", null, LivingChain.Empty);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException ex)
        {
            AppLog.For<PrismaReviewEngine>().LogDebug("Could not delete a living parent's temporary archive: {Message}", LogText.Sanitize(ex.Message));
        }
    }
}
