namespace LocalGPT.Components.Layout;

/// <summary>
/// Renders the theme switcher container Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
/// </summary>
public partial class ThemeSwitcherContainer
{
    private bool savingSky;
    private string? skyInput;
    private string? skyMessage;

    private void EditSkyColor(string text)
    {
        try
        {
            skyInput = text;
            skyMessage = null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("ThemeSwitcherContainer.EditSkyColor failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Task SaveGlassAsync(int value)
    {
        try
        {
            return SaveSkyAsync(Themes.Sky.Enabled, Themes.Sky.Accent, Math.Clamp(value, 0, 100));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("ThemeSwitcherContainer.SaveGlassAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task SaveSkyAsync(bool enabled, string? color, int? glassPercent = null)
    {
        if (savingSky || Themes.ThemeChangeRequestDispatcher is not { } dispatcher) return;
        var accent = string.IsNullOrWhiteSpace(color) ? null : color.Trim();
        if (accent != null && (accent.Length != 7 || accent[0] != '#' || !accent.Skip(1).All(char.IsAsciiHexDigit)))
        {
            skyMessage = T("Enter # followed by six hexadecimal digits.");
            return;
        }
        savingSky = true;
        try
        {
            await dispatcher.SaveSkyAsync(new(enabled, accent, glassPercent ?? Themes.Sky.GlassPercent)).ConfigureAwait(true) /* renderer-affine lifecycle continuation */;
            if (glassPercent is null) skyInput = null;
            skyMessage = null;
        }
        catch (Exception ex)
        {
            Logger.LogWarning("Sky preference could not be saved ({Reason}).", ex.GetType().Name);
            skyMessage = T("Could not save this preference in the browser.");
        }
        finally { savingSky = false; }
    }
}
