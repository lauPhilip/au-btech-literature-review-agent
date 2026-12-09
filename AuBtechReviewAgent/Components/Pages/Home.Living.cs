using System.IO;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent.Components.Pages;

// Updating a living review from the site (decision 0029, step L6). A finished living run that this browser started,
// and that has not retired, offers "Update this review", which opens /review?method=living&update={run}: the form is
// filled from that run, as "New review with these settings" fills it, and says what the update does. Runs are deleted
// after a few days, so the living form also takes the archive of the latest version (LoadParentArchiveAsync): it is
// checked at once, as the parent of an update is (PrismaReviewEngine.CheckParent), and kept in a temporary file that is
// deleted when it is used, replaced or the page closes; the form is filled from its ledger. On Start, after the run is
// admitted and counted, the new run's folder is seeded with the earlier run's archive (SeedUpdateAsync on the engine);
// a refused parent gives the run back and says why. The update's request is the earlier version's own
// (LivingUpdate.RequestFor) with this browser's keys, so the search is repeated as it was and changes to the form are
// not used, which the notice says.
public partial class Home
{
    [SupplyParameterFromQuery(Name = "update")] public Guid? Update { get; set; }

    internal Guid? updateOf;
    private Guid? prefilledUpdate;
    private AuBtechReviewAgent.ReviewRequest? updateRequest;
    private FileStream? uploadedParent;
    internal string? archiveProblem;
    internal bool readingArchive;

    internal bool Updating => updateOf != null || uploadedParent != null;

    internal bool CheckUpdateParameter()
    {
        if (Update is not Guid id || id == Guid.Empty || id == prefilledUpdate || isSearching) return false;
        prefilledUpdate = id;
        DropUploadedParent();
        PrefillFrom(id);
        var earlier = ReviewEngine.LoadState(id);
        if (earlier == null || !AuBtechReviewAgent.LivingProfile.IsLiving(earlier.Method))
        {
            updateOf = null;
            prefillNotice = "That run is not a living review on this server, so it cannot be updated here.";
            return true;
        }
        updateOf = id;
        if (earlier.Living != null) livingPlan = earlier.Living;
        prefillNotice = UpdateNotice(AuBtechReviewAgent.LivingPaperText.VersionOf(earlier));
        return true;
    }

    private static string UpdateNotice(string version) =>
        $"This starts an update of version {version} of this living review. " +
        "It repeats the search with the same question, criteria, sources and search strings, screens only records no earlier version screened, " +
        "and makes the next version. Changes to the form are not used.";

    internal async Task LoadParentArchiveAsync(InputFileChangeEventArgs e)
    {
        archiveProblem = null;
        DropUploadedParent();
        if (AuBtechReviewAgent.ArchiveUpload.Refuse(e.File.Name, e.File.Size) is { } refused) { archiveProblem = refused; return; }
        if (!Actions.TryTake(AuBtechReviewAgent.ActionLimiter.VerifyUpload, clientAddress, out string limited)) { archiveProblem = limited; return; }
        readingArchive = true;
        var file = new FileStream(Path.Join(Path.GetTempPath(), $"living-upload-{Guid.NewGuid():N}.zip.tmp"), FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, 81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            await using (var upload = e.File.OpenReadStream(AuBtechReviewAgent.ArchiveUpload.MaxMb * 1024L * 1024L))
                await upload.CopyToAsync(file);
            file.Position = 0;
            var parent = await Task.Run(() => ReviewEngine.CheckParent(file));
            if (!parent.Accepted)
            {
                archiveProblem = string.Join(" ", parent.Problems);
                return;
            }
            PrefillFrom(parent.Ledger!);
            updateOf = null;
            livingPlan = parent.Ledger!.Living ?? livingPlan;
            prefillNotice = UpdateNotice(parent.Version);
            uploadedParent = file;
        }
        catch (IOException ex) when (ex.Message.Contains("exceeds", StringComparison.OrdinalIgnoreCase))
        {
            archiveProblem = $"The file is larger than {AuBtechReviewAgent.ArchiveUpload.MaxMb} MB.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            Logger.LogInformation("A living archive could not be read: {Message}", AuBtechReviewAgent.LogText.Sanitize(ex.Message));
            archiveProblem = "The file could not be read as a run archive.";
        }
        finally
        {
            readingArchive = false;
            if (uploadedParent != file) await file.DisposeAsync();
        }
    }

    internal void DropUploadedParent()
    {
        uploadedParent?.Dispose();
        uploadedParent = null;
    }

    internal bool CanUpdate(AuBtechReviewAgent.ReviewState? run) =>
        run != null && canEdit && AuBtechReviewAgent.LivingProfile.IsLiving(run.Method) && run.CompletedUtc != null && !AuBtechReviewAgent.LivingNoteText.Retires(run);

    internal async Task<string?> SeedUpdateAsync(Guid runId)
    {
        updateRequest = null;
        if (!IsLiving)
        {
            DropUploadedParent();
            return null;
        }
        AuBtechReviewAgent.LivingParentCheck parent;
        if (uploadedParent is { } archive)
        {
            archive.Position = 0;
            parent = await ReviewEngine.SeedUpdateAsync(archive, runId);
            DropUploadedParent();
        }
        else if (updateOf is Guid parentRun)
            parent = await ReviewEngine.SeedUpdateAsync(parentRun, runId);
        else
            return null;
        if (!parent.Accepted) return string.Join(" ", parent.Problems);
        updateRequest = AuBtechReviewAgent.LivingUpdate.RequestFor(parent.Ledger!, runKeys);
        updateOf = null;
        return null;
    }

    internal AuBtechReviewAgent.ReviewRequest ForUpdate(AuBtechReviewAgent.ReviewRequest typed) =>
        updateRequest is { } update ? update with { ReframeWhenTooFew = false } : typed;
}
