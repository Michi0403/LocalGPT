using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>One JSONL row shared by text dataset preparation, replay and the offline exchange.</summary>
internal sealed record ModelTrainingExample(
    [property: JsonPropertyName("prompt")] string Prompt,
    [property: JsonPropertyName("completion")] string Completion);

/// <summary>Identities and aggregate counts for an offline review. Contains no training or held-out text.</summary>
public sealed record ModelTrainingExchangeReview(string InstallationId, string PackageId, string CheckpointSha256,
    string ReviewSha256, int TrainSamples, int EvalSamples, int TrainFamilies, int EvalFamilies, int SharedAnswers);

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


/// <summary>One reviewed local image, its exact bytes and its training or held-out role.</summary>
public sealed record ModelTrainingImageLoraSample(string RelativePath, string ImageSha256, string Caption, string Family, bool Evaluation);

/// <summary>Exact inputs for one approved offline Stable Diffusion UNet LoRA attempt.</summary>
public sealed class ModelTrainingImageLoraRequest
{
    public string CheckpointInstallationId { get; set; } = string.Empty;
    public string CheckpointRevision { get; set; } = string.Empty;
    public string WorkspaceName { get; set; } = string.Empty;
    public IReadOnlyList<ModelTrainingImageLoraSample> Samples { get; set; } = [];
}

/// <summary>Reviews one opt-in image serving deployment or revokes it without modifying the base model.</summary>
public sealed class GraftImageLoraDeploymentRequest
{
    public Guid AttemptId { get; set; }
    public string CheckpointInstallationId { get; set; } = string.Empty;
    public string CheckpointRevision { get; set; } = string.Empty;
    public string AdapterSha256 { get; set; } = string.Empty;
    public bool Active { get; set; }
}

/// <summary>One reviewed local WAV, its exact bytes and its training or held-out role.</summary>
public sealed record ModelTrainingWhisperLoraSample(string RelativePath, string AudioSha256, string Transcript, string Family, bool Evaluation);

/// <summary>Exact inputs for one approved offline multilingual Whisper LoRA attempt.</summary>
public sealed class ModelTrainingWhisperLoraRequest
{
    public string CheckpointInstallationId { get; set; } = string.Empty;
    public string CheckpointRevision { get; set; } = string.Empty;
    public string WorkspaceName { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public IReadOnlyList<ModelTrainingWhisperLoraSample> Samples { get; set; } = [];
}

/// <summary>Approves or revokes explicit test serving of one verified Whisper adapter and exact held-out recording.</summary>
public sealed class GraftWhisperLoraTestDeploymentRequest
{
    public Guid AttemptId { get; set; }
    public string CheckpointInstallationId { get; set; } = string.Empty;
    public string CheckpointRevision { get; set; } = string.Empty;
    public string AdapterSha256 { get; set; } = string.Empty;
    public string HeldOutAudioSha256 { get; set; } = string.Empty;
    public bool Active { get; set; }
}

/// <summary>One reviewed original, instruction and edited target with separate exact byte identities.</summary>
public sealed record ModelTrainingImageEditLoraSample(string SourceRelativePath, string SourceSha256,
    string Instruction, string TargetRelativePath, string TargetSha256, string Family, bool Evaluation);

/// <summary>Exact inputs for one approved offline InstructPix2Pix edit LoRA attempt.</summary>
public sealed class ModelTrainingImageEditLoraRequest
{
    public string CheckpointInstallationId { get; set; } = string.Empty;
    public string CheckpointRevision { get; set; } = string.Empty;
    public string WorkspaceName { get; set; } = string.Empty;
    public IReadOnlyList<ModelTrainingImageEditLoraSample> Samples { get; set; } = [];
}

/// <summary>Authorizes or revokes the exact held-out source and instruction on a verified edit adapter.</summary>
public sealed class GraftImageEditLoraTestRequest
{
    public Guid AttemptId { get; set; }
    public string CheckpointInstallationId { get; set; } = string.Empty;
    public string CheckpointRevision { get; set; } = string.Empty;
    public string AdapterSha256 { get; set; } = string.Empty;
    public string HeldOutSourceSha256 { get; set; } = string.Empty;
    public string InstructionSha256 { get; set; } = string.Empty;
    public bool Active { get; set; }
}
