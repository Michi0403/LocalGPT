using System.Text.Json;

namespace LocalGPT.BusinessObjects;

/// <summary>One served route or registered checkpoint and the next step for text LoRA.</summary>
public sealed record ModelTrainingCatalogEntry(string Model, string Provider, string? Endpoint, string? SelectionKey,
    string? ProviderRevision, string? CheckpointInstallationId, string? CheckpointRevision, string Status, string Detail,
    bool AcceptsOllamaManifest = false);

/// <summary>Identifies the operator-selected checkpoint and, optionally, the exact provider revision it is intended to reproduce.</summary>
public sealed record ModelTrainingBaseSelection(string? Folder, string? InstallationId, string? SelectionKey, string? ProviderRevision,
    string? OllamaManifestPath = null);

/// <summary>One reviewed example of an exact DX invocation and its optional expected result fields.</summary>
public sealed record ModelTrainingDxCase(string Label, string Prompt, string Function, JsonElement Arguments, bool Evaluation,
    JsonElement? ExpectedResult, string? Family = null);
