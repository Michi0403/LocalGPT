namespace LocalGPT.BusinessObjects;

/// <summary>One approved clip and caption, with an explicit conditioning image for image-to-video.</summary>
public sealed record GraftVideoLoraSample(string ClipPath, string ClipSha256, string Caption, string Family, bool Evaluation,
    string? ConditionPath = null, string? ConditionSha256 = null);

/// <summary>Training request for one exact local CogVideoX checkpoint and reviewed workspace dataset.</summary>
public sealed class GraftVideoLoraTrainingRequest
{
    public string Mode { get; set; } = string.Empty;
    public string CheckpointInstallationId { get; set; } = string.Empty;
    public string CheckpointRevision { get; set; } = string.Empty;
    public string WorkspaceName { get; set; } = string.Empty;
    public IReadOnlyList<GraftVideoLoraSample> Samples { get; set; } = [];
}

/// <summary>Approve or roll back one specific video mode, checkpoint and verified adapter.</summary>
public sealed class GraftVideoLoraDeploymentRequest
{
    public string Mode { get; set; } = string.Empty;
    public Guid AttemptId { get; set; }
    public string CheckpointInstallationId { get; set; } = string.Empty;
    public string CheckpointRevision { get; set; } = string.Empty;
    public string AdapterSha256 { get; set; } = string.Empty;
    public bool Active { get; set; }
}
