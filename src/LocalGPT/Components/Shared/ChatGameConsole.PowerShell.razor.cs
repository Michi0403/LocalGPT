using Microsoft.JSInterop;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;

namespace LocalGPT.Components.Shared;

/// <summary>Offers reviewed PowerShell drafts independently of the operator form and submit handler.</summary>
public partial class ChatGameConsole
{
    /// <summary>One read-only suggestion with its primary documentation source.</summary>
    /// <param name="Title">Short action label.</param>
    /// <param name="Keywords">Local matching terms for use without a model.</param>
    /// <param name="Command">Fixed command text, never interpolated from the query.</param>
    /// <param name="Source">Microsoft Learn page relative to the English documentation root.</param>
    private sealed record ShellCard(string Title, string Keywords, string Command, string Source);

    /// <summary>Browser council selection, without any executable model output.</summary>
    /// <param name="Index">Selected card or minus one.</param>
    /// <param name="Completed">Number of reviewers who replied.</param>
    /// <param name="Expected">Number of saved models admitted.</param>
    private sealed record ShellVote(int Index, int Completed, int Expected);

    /// <summary>Reviewed PowerShell reference commands for common setup tasks.</summary>
    private readonly ShellCard[] shellCards =
    [
        new("Show PATH folders", "path folders environment variable pfad", "$env:PATH -split [IO.Path]::PathSeparator", "powershell/module/microsoft.powershell.core/about/about_environment_variables"),
        new("Find compiler and developer tools", "where find finds tool tools compiler dotnet node python gh github ollama command commands executable", "Get-Command gh,git,dotnet,pwsh,node,python,ollama -All -ErrorAction SilentlyContinue", "powershell/module/microsoft.powershell.core/get-command"),
        new("List .NET SDKs", ".net sdk sdks dotnet installed versions", "dotnet --list-sdks", "dotnet/core/tools/dotnet"),
        new("List .NET runtimes", "asp.net aspnet runtime runtimes", "dotnet --list-runtimes", "dotnet/core/tools/dotnet"),
        new("Show PowerShell version", "pwsh powershell version", "$PSVersionTable.PSVersion", "powershell/module/microsoft.powershell.core/about/about_automatic_variables"),
        new("List running processes", "running process processes cpu memory ram prozesse", "Get-Process | Sort-Object WorkingSet64 -Descending | Select-Object -First 10 Name,Id,WorkingSet64", "powershell/module/microsoft.powershell.management/get-process"),
        new("List files in this folder", "files directory ls dir contents dateien", "Get-ChildItem -LiteralPath .", "powershell/module/microsoft.powershell.management/get-childitem"),
        new("Explain command discovery", "help examples hilfe", "Get-Help Get-Command -Examples", "powershell/module/microsoft.powershell.core/get-help")
    ];

    /// <summary>Explicit question, separate from private console history.</summary>
    private string shellQuestion = "";
    /// <summary>Whether saved browser models should review the question.</summary>
    private bool shellCouncil = true;
    /// <summary>Prevents overlapping browser reviews.</summary>
    private bool askingShell;
    /// <summary>Human-readable outcome for the current review.</summary>
    private string shellAdvice = "";
    /// <summary>Only a reviewed command may be staged.</summary>
    private ShellCard? suggestedShell;
    /// <summary>Current, verified public evidence provided to this browser only.</summary>
    private (string Label, string Excerpt)? shellReference;

    /// <summary>Requests a local command selection without passing terminal output, prior commands or tool access.</summary>
    /// <returns>Completes when the preview or recovery hint is visible.</returns>
    private async Task AskTacoShellAsync()
    {
        if (askingShell) return;
        try
        {
            askingShell = true;
            suggestedShell = null;
            shellReference = null;
            shellAdvice = "Checking the local command cards…";
            await using var adviser = await JS.InvokeAsync<IJSObjectReference>("import", "./taco-model/operator-advice.mjs");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(consoleRenderToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(95));
            if (shellCouncil) shellReference = await ShellReferences.GetCommandReferenceAsync(timeout.Token);
            var vote = await adviser.InvokeAsync<ShellVote>("suggest", timeout.Token, shellQuestion, shellCards, shellCouncil, shellReference?.Excerpt);
            suggestedShell = vote.Index >= 0 && vote.Index < shellCards.Length ? shellCards[vote.Index] : null;
            shellAdvice = (vote.Expected == 0 ? "Offline reference" : $"Taco Gent · {vote.Completed}/{vote.Expected} replied") +
                (suggestedShell is null ? " · Try PATH, SDKs, processes, PowerShell version or installed tools." : " · Review before running.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogDebug("PowerShell advice cancelled.");
            if (consoleRenderToken.IsCancellationRequested) throw;
            shellAdvice = "Review cancelled.";
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Browser command review unavailable ({Type}).", exception.GetType().Name);
            shellAdvice = "Browser review unavailable. Uncheck saved models to use the offline reference.";
        }
        finally
        {
            askingShell = false;
        }
    }

    /// <summary>Places a reviewed draft in an empty PowerShell editor. The existing Run action is separate.</summary>
    private void StageShellDraft()
    {
        try
        {
            if (operatorShell != LocalConsoleShellKind.PowerShell || operatorSubmitting || !string.IsNullOrEmpty(operatorInput) || suggestedShell is null)
                return;
            operatorInput = suggestedShell.Command;
            shellAdvice = "Draft copied. Edit it or press Run when ready.";
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Staging the command failed ({Type}).", exception.GetType().Name);
            shellAdvice = "Could not stage this draft.";
        }
    }
}
