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

    private string Asset(string path) => FileVersionProvider.AddFileVersionToPath("/", path);
    private string Label(string key, string fallback) => Localization.Get($"Companion.{key}", fallback: fallback);

    protected override async Task OnInitializedAsync()
    {
        explanations = await Companion.ReadAsync(HttpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None);
        controlsGuide = InstalledGuide("guide/chat-controls.html");
        setupGuide = InstalledGuide("guide/setup-controls.html");
    }

    private string? InstalledGuide(string path) =>
        Documentation.GetHtmlFilePath(path) is null ? null : "/help-docs/" + path;
}
