namespace AuBtechReviewAgent.Components.Pages;

// The pause when screening left too few studies (issue #1384), as the page follows it. While the run waits, the page
// shows ReframePanel with the suggestions from the ledger. "Go on" sends the choice and the run continues. A new
// phrase sends the choice, which stops the run as cancelled, and opens the form for a new run: the settings of the
// stopped run are copied, the query is the new phrase, and the search strings are left for the model to propose again.
// The new run names the stopped one (ReframesRun), so its protocol links them. Only the browser that started the run
// can choose, through the run's edit key.
public partial class Home
{
    internal bool awaitingReframe;
    internal AuBtechReviewAgent.ReframeFile? reframe;
    internal bool reframeSending;
    internal string? reframeError;
    internal Guid? reframesRun;

    internal void ApplyReframe(AuBtechReviewAgent.ReviewState state)
    {
        awaitingReframe = stage == AuBtechReviewAgent.RunStages.StageAwaitingReframe && ReviewEngine.IsAwaitingReframe(currentSessionId);
        reframe = awaitingReframe ? state.Reframe : null;
    }

    internal void OnReframeChosen(AuBtechReviewAgent.ReframeChoice choice)
    {
        reframeSending = true;
        reframeError = null;
        var stopped = currentSessionId;
        if (!ReviewEngine.SubmitReframe(stopped, choice, editKey))
        {
            reframeError = "This run is no longer waiting for you (it may have timed out or the server restarted).";
            reframeSending = false;
            StateHasChanged();
            return;
        }
        awaitingReframe = false;
        reframe = null;
        reframeSending = false;
        string? query = AuBtechReviewAgent.TopicReframe.CleanQuery(choice.Query);
        if (choice.Continue || query == null)
        {
            stage = AuBtechReviewAgent.RunStages.StageSynthesizing;
            StateHasChanged();
            return;
        }
        Unsubscribe();
        isSearching = false;
        PrefillFrom(stopped);
        searchQuery = query;
        reviewedSearchStrings = null;
        reframesRun = stopped;
        prefillNotice = $"The earlier run stopped so you can search again for \"{query}\". Its other settings were copied. Check them and press Start review.";
        Nav.NavigateTo("/review", replace: true);
    }
}
