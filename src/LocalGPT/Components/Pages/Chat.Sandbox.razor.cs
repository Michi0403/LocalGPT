using Microsoft.AspNetCore.Components;

namespace LocalGPT.Components.Pages;

/// <summary>Owns the chat controls for starting and observing a sandbox session.</summary>
public partial class Chat
{
    [SupplyParameterFromQuery(Name = "browserSandbox")]
    private string? BrowserSandbox { get; set; }
}
