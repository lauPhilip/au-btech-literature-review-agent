namespace AuBtechReviewAgent.Components.Pages;

// A living review's report page (decision 0029, step L5) is the systematic page with the parts main.tex adds, drawn by
// SpecMatrixLiving.razor from the same code-written texts: the version under the title (ArticleInfo), "Changes in this
// version" before the introduction, "Living mode" at the head of the methods, and the version history, the method
// compared with the previous version and the PRISMA-LSR items in the appendix. A quiet update has no paper, so its page
// is the short update note (SpecMatrixLivingNote.razor). livingVersion is null for every other run.
public partial class SpecMatrix
{
    internal string? livingVersion;

    internal void LoadLiving(AuBtechReviewAgent.ReviewState? state) => livingVersion = AuBtechReviewAgent.LivingPaperText.VersionOf(state);
}
