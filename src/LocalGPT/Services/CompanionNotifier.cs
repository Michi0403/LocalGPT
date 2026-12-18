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
        await DeliverAsync("localGptCompanion.notify", cue, [cue.ToString(), anger.ToString()], cancellationToken);
    }

    public ValueTask ShowMeetingAsync(Guid occurrence, Guid? conversation, Guid? councilSession,
        bool attention, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (occurrence == Guid.Empty) throw new ArgumentException("Missing calendar occurrence.", nameof(occurrence));
        var cue = attention ? CompanionEvent.MeetingAttention : CompanionEvent.MeetingCompleted;
        return DeliverAsync("localGptCompanion.meeting", cue,
            [cue.ToString(), occurrence, conversation, councilSession], cancellationToken);
    }

    private async ValueTask DeliverAsync(string method, CompanionEvent cue, object?[] args, CancellationToken cancellationToken)
    {
        try
        {
            await browser.InvokeVoidAsync(method, cancellationToken, args);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or InvalidOperationException or OperationCanceledException)
        {
            // A closed circuit or an unavailable portrait cannot invalidate a successful provider check.
            logger.LogDebug("Companion cue {Cue} unavailable ({Reason}).", cue, ex.GetType().Name);
        }
    }
}
