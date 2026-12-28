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
    /// <summary>Temporary API key until selection or navigation.</summary>
    private string claudeKey = "";
    /// <summary>Catalog returned to this operator.</summary>
    private OptionalChatProviders.Choice[] cloudChoices = [];
    /// <summary>Which catalog owns the selection.</summary>
    private bool choosingClaude;
    /// <summary>Exact model chosen for activation.</summary>
    private string cloudModel = "";
    /// <summary>Bounded outcome without credentials or raw provider errors.</summary>
    private string cloudNotice = "";
    /// <summary>Tracks the pending interaction and cancels it when navigating away.</summary>
    private CancellationTokenSource? cloudOperation;

    /// <summary>Applies an explicit local setup action without editing existing OpenAI keys or local defaults.</summary>
    /// <param name="action">Visible button selected by the operator.</param>
    /// <returns>Completes after the sign-in, discovery, activation or disconnect finishes.</returns>
    private async Task ChangeCloudAsync(string action)
    {
        if (!localCloudEditor || cloudOperation is not null) return;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            cloudOperation = timeout;
            cloudNotice = T("Install.Cloud.Pending", "Waiting for the selected provider…");
            if (action == "enable")
            {
                if (!cloudChoices.Any(item => item.Id == cloudModel)) throw new ArgumentException();
                await CloudProviders.EnableAsync(choosingClaude, claudeKey, cloudModel, true, timeout.Token);
                claudeKey = cloudModel = "";
                cloudChoices = [];
                cloudNotice = T("Install.Cloud.Enabled", "Model enabled. Reload Chat or the Council editor to refresh the model list.");
                return;
            }

            cloudChoices = [];
            cloudModel = "";
            if (action is "disconnect-plan" or "disconnect-claude")
            {
                claudeKey = "";
                cloudNotice = await CloudProviders.DisconnectAsync(action == "disconnect-claude", timeout.Token)
                    ? T("Install.Cloud.Off", "Disconnected locally. Reload open chats to update their model lists.")
                    : T("Install.Cloud.Revoke", "Local credentials cleared. Remote revocation was not confirmed. Disconnect the app in ChatGPT settings.");
                return;
            }
            choosingClaude = action == "claude";
            if (!choosingClaude) claudeKey = "";
            if (action == "connect")
            {
                welcomePlan = await CloudProviders.ConnectAsync(link => InvokeAsync(() =>
                {
                    planLink = link;
                    StateHasChanged();
                }), timeout.Token);
                planLink = null;
            }
            cloudChoices = await CloudProviders.DiscoverAsync(choosingClaude, claudeKey, timeout.Token);
            cloudNotice = cloudChoices.Length > 0 ? T("Install.Cloud.Choose", "Choose a model to make it available in Chat and Councils.")
                : T("Install.Cloud.Empty", "This account returned no eligible models.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogDebug("Cloud setup cancelled.");
            cloudNotice = T("Install.Cloud.Cancel", "Setup cancelled or timed out.");
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Optional provider setup failed ({Type}).", exception.GetType().Name);
            cloudNotice = T("Install.Cloud.Error", "Setup did not finish. Check account access, network and model permissions, then try again.");
        }
        finally
        {
            cloudOperation = null;
            planLink = null;
        }
    }
}
