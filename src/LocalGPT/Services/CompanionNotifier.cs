using LocalGPT.Interfaces;
using Microsoft.JSInterop;

namespace LocalGPT.Services;

/// <summary>Delivers a cue across render islands without coupling the page to the companion UI.</summary>
public sealed class CompanionNotifier(IJSRuntime browser, ILogger<CompanionNotifier> logger) : ICompanionNotifier
{
    public async ValueTask ShowAsync(CompanionEvent cue, CompanionAnger anger = CompanionAnger.Automatic,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(cue)) throw new ArgumentOutOfRangeException(nameof(cue));
        if (!Enum.IsDefined(anger)) throw new ArgumentOutOfRangeException(nameof(anger));
        try
        {
            await browser.InvokeVoidAsync("localGptCompanion.notify", cancellationToken, cue.ToString(), anger.ToString());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or InvalidOperationException or OperationCanceledException)
        {
            // A closed circuit or an unavailable portrait cannot invalidate a successful provider check.
            logger.LogDebug("Companion cue {Cue} unavailable ({Reason}).", cue, ex.GetType().Name);
        }
    }
}
