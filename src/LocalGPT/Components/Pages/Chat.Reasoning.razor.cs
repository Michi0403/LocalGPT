using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;

namespace LocalGPT.Components.Pages;

/// <summary>Isolates one-chat reasoning overrides from draft and approved Council performance presets.</summary>
public partial class Chat
{
    private readonly Dictionary<(string Key, string Digest), OllamaThinkingChoice[]> inspectedEfforts = [];
    private readonly Dictionary<(string Key, string Digest), OllamaThinkingChoice?> draftEfforts = [];
    private Guid? draftPreset;
    private bool checkingEfforts;
    private string DefaultEffort => L("Chat.Effort.Default", "Provider default");

    /// <summary>Resolve the current editor membership, including edits to an already running Council.</summary>
    private ProviderModelReference[] EffortMembers => OllamaCandidates
        .Where(c => CouncilEditorModelNames.Contains(c.SelectionKey, StringComparer.OrdinalIgnoreCase))
        .Select(c => c.ToReference()).ToArray();

    /// <summary>Use only provider-advertised choices for the exact route and revision.</summary>
    private OllamaThinkingChoice[] EffortsFor(ProviderModelReference model)
    {
        try
        {
            return model.ThinkingChoices.Length > 0 ? model.ThinkingChoices :
                inspectedEfforts.GetValueOrDefault((model.SelectionKey, model.RevisionDigest)) ?? [];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("EffortsFor could not resolve the model setting ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Ask selected Ollama hosts for capabilities without sending a prompt.</summary>
    /// <param name="models">Solo session or selected Council participants.</param>
    /// <returns>Completes once the dropdowns have current local model details.</returns>
    private async Task CheckEffortsAsync(ProviderModelReference[] models)
    {
        if (checkingEfforts) return;
        try
        {
            checkingEfforts = true;
            await ProviderModels.InspectSelectedModelCapabilitiesAsync(models, componentLifetimeToken);
            foreach (var model in models)
                inspectedEfforts[(model.SelectionKey, model.RevisionDigest)] = model.ThinkingChoices;
            if (!models.Any(m => m.ThinkingChoices.Length > 0))
                modelStatus = L("Chat.Effort.None", "No reasoning controls were reported. Check that the selected model is available.");
        }
        catch (OperationCanceledException) when (componentLifetimeToken.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Reasoning discovery failed ({Type}).", ex.GetType().Name);
            modelStatus = L("Chat.Effort.Failed", "Could not check model support. Refresh the model list and try again.");
        }
        finally { checkingEfforts = false; }
    }

    /// <summary>A pending choice applies only to the same preset and exact route.</summary>
    private string PresetEffort(ProviderModelReference model)
    {
        try
        {
            return draftPreset == SelectedHardwarePerformancePreset?.Id &&
                draftEfforts.TryGetValue((model.SelectionKey, model.RevisionDigest), out var choice)
                ? choice?.Label ?? DefaultEffort : SelectedHardwarePerformancePreset?.EffortFor(model)?.Label ?? DefaultEffort;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("PresetEffort could not resolve the model setting ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Only the solo picker takes effect immediately. Council edits require Save current.</summary>
    /// <param name="model">Model whose advertised choices own this picker.</param>
    /// <param name="value">Visible choice or provider default.</param>
    /// <param name="session">Captured solo session, null for a Council preset.</param>
    private void PickEffort(ProviderModelReference model, string value, ChatClientSession? session = null)
    {
        try
        {
            var choice = EffortsFor(model).SingleOrDefault(e => e.Label == value);
            if (choice is null && value != DefaultEffort) return;
            if (session is not null)
            {
                if (session.SelectionKey == model.SelectionKey) session.Reasoning = choice;
                return;
            }
            if (draftPreset != SelectedHardwarePerformancePreset?.Id) draftEfforts.Clear();
            draftPreset = SelectedHardwarePerformancePreset?.Id;
            draftEfforts[(model.SelectionKey, model.RevisionDigest)] = choice;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Could not select reasoning ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Merge explicit edits only. Preserve unedited members, measured revisions and other hosts.</summary>
    /// <returns>Settings for the existing preset column, or null when no overrides remain.</returns>
    private string? EditedEfforts()
    {
        try
        {
            var existing = SelectedHardwarePerformancePreset?.ThinkingSettingsJson;
            if (draftPreset != SelectedHardwarePerformancePreset?.Id || draftEfforts.Count == 0) return existing;
            var saved = string.IsNullOrEmpty(existing) ? new List<HardwareThinkingSetting>() :
                JsonSerializer.Deserialize<List<HardwareThinkingSetting>>(existing) ?? [];
            foreach (var model in EffortMembers)
            {
                if (!draftEfforts.TryGetValue((model.SelectionKey, model.RevisionDigest), out var choice)) continue;
                saved.RemoveAll(e => e.SelectionKey == model.SelectionKey);
                if (choice is not null)
                {
                    if (!EffortsFor(model).Contains(choice)) throw new InvalidOperationException("Refresh model support before saving.");
                    saved.Add(new(model.SelectionKey, model.RevisionDigest, choice));
                }
            }
            return saved.Count == 0 ? null : JsonSerializer.Serialize(saved);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Could not update preset reasoning ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
