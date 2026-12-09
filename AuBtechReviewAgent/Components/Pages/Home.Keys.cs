using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AuBtechReviewAgent.Components.Pages;

// The API keys dialog, edit access to a run, copying its link and deleting it. When the dialog opens, the next render
// moves the focus into it (OnAfterRenderAsync). The run's edit key is read from this browser's storage, once per run:
// only the browser that started a run has it. Deleting removes the finished run shown on this page, with its folder,
// report and downloaded papers.
public partial class Home
{
    internal bool confirmDelete;
    internal bool keyModalJustOpened;

    internal void OpenKeyModal()
    {
        showKeyModal = true;
        keyModalJustOpened = true;
    }

    internal async Task CloseKeyModal()
    {
        showKeyModal = false;
        await ReturnFocusFromDialog();
    }

    internal async Task KeyDialogKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Escape") await CloseKeyModal();
    }

    internal async Task ReturnFocusFromDialog()
    {
        try { await JS.InvokeVoidAsync("traceableReview.releaseFocus"); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("Could not return focus after the key dialog: {Message}", ex.Message);
        }
    }

    internal async Task SaveSessionKeys()
    {
        string sMistral = AuBtechReviewAgent.KeyCleaner.SanitizeApiKey(modalMistral);
        string sElsevier = AuBtechReviewAgent.KeyCleaner.SanitizeApiKey(modalElsevier);
        string sIeee = AuBtechReviewAgent.KeyCleaner.SanitizeApiKey(modalIeee);
        string sScholar = AuBtechReviewAgent.KeyCleaner.SanitizeApiKey(modalScholar);

        var provider = modalProviderProfile;
        bool local = provider == AuBtechReviewAgent.ModelProvider.OpenAICompatible;
        sessionKeys = new AuBtechReviewAgent.UserApiKeys(sMistral, sElsevier, sIeee, sScholar,
            provider == AuBtechReviewAgent.ModelProvider.Mistral ? null : provider.Name,
            local ? modalLocalUrl.Trim() : null, local ? modalLocalModel.Trim() : null);

        string jsonPayload = JsonSerializer.Serialize(sessionKeys);
        await SessionStorage.SetAsync("encrypted_byok_payload", jsonPayload);

        adminToken = modalAdminToken.Trim();
        if (string.IsNullOrEmpty(adminToken)) await SessionStorage.DeleteAsync("developer_access_token");
        else await SessionStorage.SetAsync("developer_access_token", adminToken);
        quotaNotice = !string.IsNullOrEmpty(adminToken) && !Quota.IsValidAdminToken(adminToken)
            ? "The developer access token was not recognised." : "";

        RefreshQuotaAndSources();
        showKeyModal = false;
        await ReturnFocusFromDialog();
        StateHasChanged();
    }

    internal async Task ClearVault()
    {
        modalMistral = modalElsevier = modalIeee = modalScholar = modalAdminToken = adminToken = "";
        modalProvider = AuBtechReviewAgent.ModelProvider.Mistral.Name;
        modalLocalUrl = modalLocalModel = "";
        sessionKeys = null;
        await SessionStorage.DeleteAsync("encrypted_byok_payload");
        await SessionStorage.DeleteAsync("developer_access_token");
        quotaNotice = "";
        RefreshQuotaAndSources();
        showKeyModal = false;
        await ReturnFocusFromDialog();
        StateHasChanged();
    }

    internal string? editKey;
    internal Guid editKeyFor;
    internal bool canEdit;

    internal async Task RefreshEditAccessAsync()
    {
        if (!hasRun || currentSessionId == Guid.Empty || editKeyFor == currentSessionId) return;
        editKeyFor = currentSessionId;
        try { editKey = await JS.InvokeAsync<string?>("traceableReview.getEditKey", currentSessionId.ToString()); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
        {
            Logger.LogDebug("Could not read the edit key: {Message}", ex.Message);
            editKey = null;
        }
        bool allowed = Runs.CanEdit(currentSessionId, editKey);
        if (allowed != canEdit)
        {
            canEdit = allowed;
            StateHasChanged();
        }
    }

    internal bool linkCopied;

    internal async Task CopyRunLink()
    {
        try { linkCopied = await JS.InvokeAsync<bool>("traceableReview.copyLink"); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException) { linkCopied = false; }
    }

    internal void DeleteRun()
    {
        confirmDelete = false;
        var id = currentSessionId;
        if (!Runs.DeleteRun(id, editKey))
        {
            failureMessage = "The run could not be deleted (it may still be running or already be gone).";
            return;
        }
        Unsubscribe();
        currentSessionId = Guid.Empty;
        State.Stats = new ReviewStats();
        State.RemovedBeforeScreening = new();
        State.SearchStringYields = new();
        State.ExclusionGroups = new();
        rawJsonLogs = "{\n  \"status\": \"Run deleted.\"\n}";
        stage = "";
        failureMessage = null;
        runInfo = null;
        Nav.NavigateTo("/review", replace: true);
    }
}
