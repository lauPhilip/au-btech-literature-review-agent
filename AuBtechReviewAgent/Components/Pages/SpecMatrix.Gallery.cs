using Microsoft.AspNetCore.Components;

namespace AuBtechReviewAgent.Components.Pages;

// The report drawn from a gallery entry's copy of the run (Runs/GalleryStore.cs), and the owner's offer to add it. The
// gallery page embeds this page with GalleryId (and GalleryVersion, the newest when not set); the report then reads the
// copy, never the run folder, and nothing on it can be changed: no edit key is asked for, so every button that needs
// one stays away. The run, the folder, the ledger and the report's own address (which the contents list links into) are
// the entry's version in the gallery, and the run's own otherwise. The owner's offer shows only with the edit key, on a
// finished run's own page, never in the gallery.
public partial class SpecMatrix
{
    [Inject] internal AuBtechReviewAgent.GalleryStore Gallery { get; set; } = default!;

    [Parameter] public string? GalleryId { get; set; }

    [Parameter] public int? GalleryVersion { get; set; }

    internal AuBtechReviewAgent.GalleryEntry? galleryEntry;

    internal bool InGallery => GalleryId != null;

    internal AuBtechReviewAgent.GalleryEntry? FindGalleryEntry() =>
        GalleryVersion is int number ? Gallery.Find(GalleryId, number) : Gallery.Find(GalleryId);

    internal Guid ReportRunId => galleryEntry?.RunId ?? State.CurrentSessionId;

    internal string ReportFolder() =>
        galleryEntry is { } entry ? Gallery.VersionFolderOf(entry.Id, entry.Version) : Runs.FolderOf(State.CurrentSessionId);

    internal string ReportHref => galleryEntry is { } entry ? AuBtechReviewAgent.GalleryCard.VersionPath(entry.Id, entry.Version) : $"/spec-matrix/{State.CurrentSessionId}";

    internal AuBtechReviewAgent.ReviewState? LoadLedger() =>
        galleryEntry != null ? AuBtechReviewAgent.GallerySnapshot.LoadLedger(ReportFolder()) : ReviewEngine.LoadState(State.CurrentSessionId);

    internal bool CanOfferToGallery => !InGallery && canEdit && Gallery.Enabled && Runs.HasOwner(State.CurrentSessionId) && !ReviewEngine.IsRunActive(State.CurrentSessionId);
}
