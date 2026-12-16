namespace LocalGPT.Components;

/// <summary>
/// Renders the app Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
/// </summary>
public partial class App
{
    private IReadOnlyList<BusinessObjects.CompanionExplanation> explanations = [];

    protected override async Task OnInitializedAsync()
    {
        explanations = await Companion.ReadAsync(HttpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None);
    }
}
