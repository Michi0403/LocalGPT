using Microsoft.AspNetCore.Components;

namespace LocalGPT.Components.Pages;

public partial class Chat
{
    [SupplyParameterFromQuery(Name = "browserSandbox")]
    private string? BrowserSandbox { get; set; }
}
