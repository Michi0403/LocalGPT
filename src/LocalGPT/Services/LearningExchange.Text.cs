using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Handles text examples shared between training workflows.</summary>
public sealed partial class LearningExchange
{
    internal interface ITrialSettings
    {
        int Rank { get; }
        double Scale { get; }
    }

    internal sealed record TextSource<T>(string BasePath, string Checkpoint, Part[] BaseFiles, TextLayer<T>[] Layers);
    internal sealed record TextLayer<T>(string Id, string Folder, Part[] Files, T Settings, [property: JsonIgnore] Source Origin);

    private async Task<TextSource<T>> ResolveTextAsync<T>(LocalAiModelInstallation model, IReadOnlyList<string> ids,
        string format, CancellationToken token) where T : class, ITrialSettings
    {
        try
        {
            if (model.Capabilities.Count != 0) throw new InvalidOperationException("Choose a local text checkpoint.");
            if (ids.Count is < 1 or > 2 || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
                throw new InvalidDataException("Choose one or two distinct adapters.");
            var inventory = await CheckpointAsync(model, token);
            var layers = new List<TextLayer<T>>(ids.Count);
            foreach (var id in ids)
            {
                var root = Folder("library", id);
                var item = await InspectAsync(root, id, model, inventory, true, null, token);
                if (item.Package.Schema != 2 || item.Package.Source.Format != format)
                    throw new InvalidOperationException("Review a template-bound package of the selected type first.");
                // Only the reduced inference settings may reach the worker. Never forward a trainer's local paths.
                var portable = await PrepareAdapterExportAsync(root, item.Package, token);
                var settings = JsonSerializer.Deserialize<T>(portable.Content, json)
                    ?? throw new InvalidDataException("Missing adapter settings.");
                layers.Add(new(id, root, item.Package.Files, settings, item.Package.Source));
            }

            if (layers is [var first, var second] && (first.Files[1].Sha256 == second.Files[1].Sha256 ||
                first.Settings.Rank + second.Settings.Rank > 1024))
                throw new InvalidDataException("Choose different weights with a combined rank up to 1024.");
            return new(model.LocalPath, inventory.WithTemplates, inventory.TextFiles, layers.ToArray());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.ResolveTextAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
