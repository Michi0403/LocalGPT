using LocalGPT.BusinessObjects;

namespace LocalGPT.Components.Pages;

/// <summary>Coordinates review-only PATH edits and explicitly confirmed user installs.</summary>
public partial class Install
{
    /// <summary>Tool selected for inspection.</summary>
    private string pathTool = "gh";
    /// <summary>Uncommitted order in this circuit.</summary>
    private ToolchainPathPreview? pathPreview;
    /// <summary>Package details at last inspection.</summary>
    private GitHubCliPackage? cliPackage;
    /// <summary>Explicit approval for the visible PATH.</summary>
    private bool pathApproved;
    /// <summary>Explicit approval for the displayed package.</summary>
    private bool packageApproved;
    /// <summary>Operator feedback without command output.</summary>
    private string pathMessage = "";
    /// <summary>Cancellation for a download on navigation.</summary>
    private CancellationTokenSource? cliTransfer;

    /// <summary>Refreshes the active path or previews a local edit. Every edit clears confirmation.</summary>
    /// <param name="action">Operation limited to the draft.</param>
    /// <param name="index">Search entry for single-row edits.</param>
    /// <param name="tool">Optional registered tool or GitHub CLI location.</param>
    private void InspectToolPath(PathEdit action = PathEdit.Inspect, int index = -1, string? tool = null)
    {
        try
        {
            pathApproved = packageApproved = false;
            pathMessage = "";
            pathTool = tool ?? pathTool;
            cliPackage = ToolchainAcquisition.GetGitHubCliPackage();
            pathPreview = ToolchainEnvironment.PreviewPath(pathTool, action == PathEdit.Inspect ? null : pathPreview, action, index);
        }
        catch (ArgumentException)
        {
            Logger.LogWarning("Invalid PATH preview input.");
            pathPreview = null;
            pathMessage = T("Install.Path.Invalid", "Enter a command name or an absolute local executable path.");
        }
        catch (Exception exception)
        {
            Logger.LogError("PATH preview failed ({Type}).", exception.GetType().Name);
            pathPreview = null;
            pathMessage = T("Install.Path.Error", "Could not inspect this tool. Check its location and permissions.");
        }
    }

    /// <summary>Commits the displayed application PATH through the existing System Variables service.</summary>
    /// <returns>Completes when the updated snapshot is available.</returns>
    private async Task ApplyToolPathAsync()
    {
        try
        {
            if (ToolchainRuntimeBusy || !pathApproved || pathPreview is not { } review ||
                review.Command != pathTool || review.Value == review.Original || review.Rows.Count == 0) return;
            ToolchainRuntimeBusy = true;
            ToolchainEnvironmentSnapshot = await ToolchainEnvironment.ChangeAsync(new()
            {
                Name = "PATH", Scope = ToolchainEnvironmentScope.Application, ExpectedPath = review.Original,
                Value = review.Value, UserConfirmed = pathApproved
            });
            InspectToolPath();
            pathMessage = T("Install.Path.Applied", "Saved for LocalGPT and newly launched tools. Open a new console to check the result.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogDebug("PATH change cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            Logger.LogWarning("PATH change failed ({Type}).", exception.GetType().Name);
            pathMessage = T("Install.Path.Stale", "Could not confirm the change. Inspect PATH again before retrying.");
        }
        finally
        {
            pathApproved = ToolchainRuntimeBusy = false;
        }
    }

    /// <summary>Checks or installs the pinned CLI after the operator reviews the target.</summary>
    /// <param name="install">Publish the verified executable or verify only.</param>
    /// <returns>Completes after the local target has been rechecked.</returns>
    private async Task AcquireCliAsync(bool install)
    {
        try
        {
            if (ToolchainRuntimeBusy || !packageApproved || cliPackage is null) return;
            ToolchainRuntimeBusy = true;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            cliTransfer = timeout;
            pathMessage = T("Install.Path.Verifying", "Verifying the GitHub CLI release…");
            await ToolchainAcquisition.VerifyGitHubCliAsync(install, packageApproved, timeout.Token);
            InspectToolPath(tool: install ? cliPackage.Destination : "gh");
            pathMessage = install
                ? T("Install.Path.Installed", "Installed GitHub CLI. Inspect the search order below before signing in.")
                : T("Install.Path.Verified", "Package and executable verified in memory. No files replaced.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogDebug("Package request cancelled.");
            pathMessage = T("Install.Path.Cancelled", "Download cancelled or timed out.");
        }
        catch (Exception exception)
        {
            Logger.LogWarning("CLI acquisition failed ({Type}).", exception.GetType().Name);
            pathMessage = T("Install.Path.TransferFailed", "Check the connection and destination. LocalGPT will not replace an existing file.");
        }
        finally
        {
            cliTransfer = null;
            packageApproved = ToolchainRuntimeBusy = false;
        }
    }
}
