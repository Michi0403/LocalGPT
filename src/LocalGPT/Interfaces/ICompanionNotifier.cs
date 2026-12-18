namespace LocalGPT.Interfaces;

/// <summary>Named UI cues only. Page data, messages and model output stay with the caller.</summary>
public enum CompanionEvent
{
    Greeting,
    ProviderConnected,
    Scratch,
    OllamaReady,
    ModelInstalled,
    BenchmarkTeamReady,
    BenchmarkCompleted,
    MeetingCompleted,
    MeetingAttention
}

/// <summary>Controls the scratch reaction. Automatic chooses a short variation locally.</summary>
public enum CompanionAnger
{
    Automatic,
    Mild,
    Annoyed,
    Furious
}

/// <summary>Optional local guidance for the current browser circuit.</summary>
public interface ICompanionNotifier
{
    ValueTask ShowAsync(CompanionEvent cue, CompanionAnger anger = CompanionAnger.Automatic,
        CancellationToken cancellationToken = default);

    /// <summary>Point to the queued occurrence without passing file paths, prompts or model text.</summary>
    ValueTask ShowMeetingAsync(Guid occurrence, Guid? conversation, Guid? councilSession,
        bool attention, CancellationToken cancellationToken = default);
}
