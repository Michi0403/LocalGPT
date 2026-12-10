namespace LocalGPT.BusinessObjects;

/// <summary>Source identity of a Story delivered from an approved LocalGPT Whisper adaptation test.</summary>
internal sealed record PublisherGraftTranscript(Guid JobId, Guid TestDeploymentId, string ModelId, string ModelRevision,
    string CheckpointSha256, string AdapterSha256, string ApprovalSha256, string AudioSha256, string TranscriptSha256, string Language);
