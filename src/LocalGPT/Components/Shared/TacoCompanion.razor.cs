using LocalGPT.BusinessObjects;

namespace LocalGPT.Components.Shared;

/// <summary>
/// Renders help before the first gesture, including when no model or chat circuit is available.
/// </summary>
public partial class TacoCompanion
{
    private IReadOnlyList<CompanionExplanation> explanations = [];
    private string? controlsGuide;
    private string? setupGuide;

    private bool IsLocalConnection => HttpContextAccessor.HttpContext?.Connection.RemoteIpAddress is { } address &&
        System.Net.IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private string Asset(string path)
    {
        try
        {
            return FileVersionProvider.AddFileVersionToPath("/", path);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoCompanion.Asset failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private string Label(string key, string fallback)
    {
        try
        {
            return Localization.Get($"Companion.{key}", fallback: fallback);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoCompanion.Label failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool canReadLocally;

    /// <summary>Offers host rendering only on the local machine and loads the existing help catalog.</summary>
    protected override async Task OnInitializedAsync()
    {
        try
        {
            canReadLocally = IsLocalConnection && Speech.IsAvailable();
            explanations = await Companion.ReadAsync(HttpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None);
            controlsGuide = InstalledGuide("guide/chat-controls.html");
            setupGuide = InstalledGuide("guide/setup-controls.html");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoCompanion.OnInitializedAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? InstalledGuide(string path)
    {
        try
        {
            return Documentation.GetHtmlFilePath(path) is null ? null : "/help-docs/" + path;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoCompanion.InstalledGuide failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
