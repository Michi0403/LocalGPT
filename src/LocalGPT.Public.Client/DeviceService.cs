using Microsoft.JSInterop;

namespace LocalGPT.PublicSite.Client;

/// <summary>Isolated browser transport for the selected origin. Only saved host labels and addresses survive a reload.</summary>
/// <param name="js">WebAssembly interop for fetch, file handles and microphone access.</param>
/// <param name="logger">Diagnostics without addresses, messages or credentials.</param>
internal sealed class DeviceService(IJSRuntime js, ILogger<DeviceService> logger) : IAsyncDisposable
{
    private IJSObjectReference? module;

    /// <summary>Run one browser operation without transferring a token into the rendered component.</summary>
    /// <typeparam name="T">Expected JSON response.</typeparam>
    /// <param name="method">Known module export selected by the component.</param>
    /// <param name="args">Action-specific values.</param>
    /// <returns>Browser-local result or the selected host's response.</returns>
    internal async Task<T> CallAsync<T>(string method, params object?[] args)
    {
        try
        {
            module ??= await js.InvokeAsync<IJSObjectReference>("import", "./devices.js");
            return await module.InvokeAsync<T>(method, args);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Companion browser operation failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (module == null) return;
            await module.InvokeVoidAsync("closeAll");
            await module.DisposeAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Companion transport disposal failed ({Type}).", ex.GetType().Name);
        }
    }
}

internal sealed record SavedHost(string Name, string Address);
internal sealed record Startup(SavedHost[] Hosts, string Address, string Invitation);
internal sealed record Choice(string Id, string Name, bool Vision = false);
internal sealed record Occurrence(Guid Id, string Title, DateTimeOffset DueUtc, string Phase, string? Summary, string? Warning);
internal sealed record Line(string Sender, string Text);
internal sealed class DeviceReply
{
    /// <summary>Show local network and HTTPS checks when a pairing request received no response.</summary>
    public bool ShowNetworkHelp { get; set; }
    public string? Error { get; set; }
    public bool Expired { get; set; }
    public bool Calendar { get; set; }
    public DateTimeOffset Expires { get; set; }
    public long MaxBytes { get; set; }
    public bool Speech { get; set; }
    public Choice[] Models { get; set; } = [];
    public Choice[] Teams { get; set; } = [];
    public Occurrence[] Activities { get; set; } = [];
    public string? Answer { get; set; }
    public string? Receipt { get; set; }
    public Guid? Conversation { get; set; }
    public bool Pending { get; set; }
    public Guid? Scheduled { get; set; }
}
internal sealed class HostState(SavedHost host)
{
    /// <summary>Recovery steps for this host only. Cleared on the next attempt.</summary>
    internal bool ShowNetworkHelp;
    /// <summary>A pending browser review can resume in this tab without persisting keys.</summary>
    internal bool Reviewing;
    internal SavedHost Host { get; } = host;
    internal DeviceReply? Catalog;
    internal string Model = "", MeetingModel = "", Prompt = "", Instructions = "", Status = "", Team = "", Title = "", Repeat = "Once", RequiredResponse = "";
    internal bool Busy, Recording, Transcribe;
    internal DateTime Start = DateTime.Now.AddHours(1);
    internal Guid? Conversation;
    internal object? Proposal;
    internal string? File;
    internal readonly HashSet<string> Council = [];
    internal readonly List<Line> Messages = [];
    internal Occurrence[] Events = [];
}
