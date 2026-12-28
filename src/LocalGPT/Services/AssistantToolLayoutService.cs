using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Shares the active profile’s toolbar layout between Layout Studio and the current interactive shell.</summary>
/// <param name="variables">Existing SQLite-backed settings boundary.</param>
/// <param name="definitions">Maintained typed variable keys.</param>
/// <param name="logger">Reports faults without persisted values.</param>
public sealed class AssistantToolLayoutService(IVariableStoreService variables, ISystemVariableDefinitionService definitions,
    ILogger<AssistantToolLayoutService> logger)
{
    /// <summary>Permitted anchors. Automatic uses the right edge on desktop and the bottom edge on compact screens.</summary>
    internal IReadOnlyList<string> Docks { get; } = ["Automatic", "Top left", "Top right", "Bottom left", "Bottom right"];
    /// <summary>Initial presentation choices, independent of temporary open and close actions.</summary>
    internal IReadOnlyList<string> Displays { get; } = ["Automatic", "Collapsed", "Expanded"];
    /// <summary>Notifies components in the same interactive circuit after an explicit save.</summary>
    internal event Action<AssistantToolLayout>? Changed;

    /// <summary>Reads typed settings, retaining usable controls if no valid entry exists.</summary>
    /// <returns>Current layout or the responsive default.</returns>
    internal async Task<AssistantToolLayout> ReadAsync()
    {
        try
        {
            var key = definitions.AssistantToolsLayout.Name;
            var raw = (await variables.ListAllAsync(key).ConfigureAwait(false)).SingleOrDefault(x => x.Name == key)?.ValueString;
            if (string.IsNullOrWhiteSpace(raw)) return new();
            var value = JsonSerializer.Deserialize<AssistantToolLayout>(raw);
            if (value is { Version: 1 } && Docks.Contains(value.Dock) && Displays.Contains(value.Display)) return value;
            logger.LogWarning("Unrecognized tools layout. Using automatic positioning.");
            return new();
        }
        catch (OperationCanceledException) { logger.LogDebug("Layout read cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogWarning("Tools layout unavailable ({Type}).", exception.GetType().Name);
            return new();
        }
    }

    /// <summary>Validates an explicit user choice before persisting JSON in the existing settings table.</summary>
    /// <param name="layout">Only supported named positions and startup modes are accepted.</param>
    /// <returns>Completes once the database accepts the edit.</returns>
    internal async Task SaveAsync(AssistantToolLayout layout)
    {
        try
        {
            if (layout.Version != 1 || !Docks.Contains(layout.Dock) || !Displays.Contains(layout.Display))
                throw new ArgumentException("Choose a supported position and display mode.");
            await variables.SetAsync(definitions.AssistantToolsLayout.Name, JsonSerializer.Serialize(layout));
            Changed?.Invoke(layout);
        }
        catch (OperationCanceledException) { logger.LogDebug("Layout save cancelled."); throw; }
        catch (ArgumentException) { logger.LogWarning("Rejected unsupported tools layout."); throw; }
        catch (Exception exception)
        {
            logger.LogError("Tools layout save failed ({Type}).", exception.GetType().Name);
            throw;
        }
    }
}
