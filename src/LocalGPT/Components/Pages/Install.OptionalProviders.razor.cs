using LocalGPT.BusinessObjects;
using LocalGPT.Services;

namespace LocalGPT.Components.Pages;

/// <summary>Local account operations in the provider workbench. Network requests are explicit.</summary>
public partial class Install
{
    /// <summary>Only the local interactive circuit may edit these credentials.</summary>
    private bool localCloudEditor;
    /// <summary>First connection usage notice.</summary>
    private bool welcomePlan;
    /// <summary>Short-lived authorization link. Never includes access or identity tokens.</summary>
    private string? planLink;
    /// <summary>Each provider tab owns a separate unsaved key, catalog, selection and status.</summary>
    private sealed class CloudEditor(OptionalProvider provider)
    {
        internal OptionalProvider Provider { get; } = provider;
        internal string Key { get; set; } = "";
        internal string Notice { get; set; } = "";
        internal OptionalChatProviders.Choice[] Choices { get; set; } = [];
        internal string Model { get; set; } = "";
        internal string Effort { get; set; } = "";
        internal OllamaThinkingChoice[] Efforts => Choices.FirstOrDefault(c => c.Id == Model)?.Efforts ?? [];
        internal OllamaThinkingChoice? Selected => Efforts.SingleOrDefault(e => e.Label == Effort);
    }

    private readonly CloudEditor[] cloudEditors = new OptionalProviderCatalog().All.Select(p => new CloudEditor(p)).ToArray();

    /// <summary>Restore enabled routes without network calls, including the model and saved reasoning preference.</summary>
    private void RestoreProviderTabs()
    {
        try
        {
            foreach (var active in CloudProviders.Enabled)
            {
                var tab = cloudEditors.Single(item => item.Provider.Kind == active.ProviderKind);
                tab.Choices = [new(active.ModelName, active.ModelName, active.ThinkingChoices)];
                SelectCloudModel(tab, active.ModelName);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Saved account tabs unavailable ({Type}).", ex.GetType().Name);
        }
    }

    /// <summary>Changing models discards the previous model's effort and suggests High only on eligible Astra routes.</summary>
    /// <param name="tab">Tab owning the catalog.</param>
    /// <param name="id">Selected catalog ID.</param>
    private void SelectCloudModel(CloudEditor tab, string id)
    {
        try
        {
            tab.Model = id;
            var saved = CloudProviders.Enabled.FirstOrDefault(item => item.ProviderKind == tab.Provider.Kind && item.ModelName == id);
            var effort = saved is not null ? CloudProviders.DefaultFor(saved) :
                tab.Provider.Plan && id == OptionalChatProviders.Astra ? new OllamaThinkingChoice(null, "high") : null;
            tab.Effort = tab.Efforts.FirstOrDefault(item => item == effort)?.Label ?? T("Install.Cloud.Default", "Provider default");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Provider model selection unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Tracks the pending interaction and cancels it when navigating away.</summary>
    private CancellationTokenSource? cloudOperation;

    /// <summary>Applies an explicit local setup action without editing existing OpenAI keys or local defaults.</summary>
    /// <param name="tab">Provider owning this interaction.</param>
    /// <param name="action">Visible button selected by the operator.</param>
    /// <returns>Completes after the sign-in, discovery, activation or disconnect finishes.</returns>
    private async Task ChangeCloudAsync(CloudEditor tab, string action)
    {
        if (!localCloudEditor || cloudOperation is not null) return;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            cloudOperation = timeout;
            tab.Notice = T("Install.Cloud.Pending", "Waiting for the selected provider…");
            var kind = tab.Provider.Kind;
            if (action == "enable")
            {
                if (!tab.Choices.Any(item => item.Id == tab.Model)) throw new ArgumentException();
                await CloudProviders.EnableAsync(kind, tab.Key.Trim(), tab.Model, tab.Selected, true, timeout.Token);
                tab.Key = "";
                tab.Notice = T("Install.Cloud.Enabled", "Saved. Select this model in Chat or add it as a Council member. Reload any open editors first.");
                return;
            }

            var previous = tab.Model;
            tab.Choices = [];
            tab.Model = tab.Effort = "";
            if (action == "disconnect")
            {
                tab.Key = "";
                tab.Notice = await CloudProviders.DisconnectAsync(kind, timeout.Token)
                    ? T("Install.Cloud.Off", "Disconnected locally. Reload open chats to update their model lists.")
                    : T("Install.Cloud.Revoke", "Local credentials cleared. Remote revocation was not confirmed. Disconnect the app in ChatGPT settings.");
                return;
            }
            if (action == "connect" && tab.Provider.Plan)
            {
                welcomePlan = await CloudProviders.ConnectAsync(link => InvokeAsync(() =>
                {
                    planLink = link;
                    StateHasChanged();
                }), timeout.Token);
                planLink = null;
            }
            tab.Choices = await CloudProviders.DiscoverAsync(kind, tab.Key.Trim(), timeout.Token);
            var selected = tab.Choices.FirstOrDefault(c => c.Id == previous)
                ?? tab.Choices.FirstOrDefault(c => tab.Provider.Plan && c.Id == OptionalChatProviders.Astra)
                ?? tab.Choices.FirstOrDefault();
            if (selected is not null) SelectCloudModel(tab, selected.Id);
            tab.Notice = selected is not null
                ? T("Install.Cloud.Choose", "Review the model below, then save it to make it available in Chat and Councils.")
                : T("Install.Cloud.Empty", "This account returned no eligible models.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogDebug("Cloud setup cancelled.");
            tab.Notice = T("Install.Cloud.Cancel", "Setup cancelled or timed out.");
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Optional provider setup failed ({Type}).", exception.GetType().Name);
            tab.Notice = T("Install.Cloud.Error", "Setup did not finish. Check account access, network and model permissions, then try again.");
        }
        finally
        {
            cloudOperation = null;
            planLink = null;
        }
    }
}
