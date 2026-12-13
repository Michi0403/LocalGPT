using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>Execution languages are advertised by installed isolation providers, not Council roles or seeded model lists.</summary>
/// <param name="Key">Stable provider/language key.</param>
/// <param name="ProviderId">Execution provider identifier.</param>
/// <param name="DisplayName">User-facing capability label.</param>
/// <param name="Runtime">Guest runtime image.</param>
/// <param name="SourceExtension">Temporary submitted source extension.</param>
public sealed record SessionSandboxLanguage(string Key, string ProviderId, string DisplayName, string Runtime, string SourceExtension);

/// <summary>Installation-time guest capability evidence, prepared by the backend rather than evaluated during Razor rendering.</summary>
public sealed record SessionSandboxRuntimeReadiness(string DisplayName, string Runtime, bool Provisioned, string Explanation);

/// <summary>A request explicitly approved by the human using the Chat session tools.</summary>
/// <param name="SessionId">Owning session ID.</param>
/// <param name="ConversationId">Optional saved conversation ID.</param>
/// <param name="ProjectId">Optional project ID.</param>
/// <param name="LanguageKey">Selected registered language.</param>
/// <param name="Source">Explicitly submitted source code.</param>
/// <param name="SourceKind">Origin of the submitted source, such as a reviewed CodeDOM preview.</param>
/// <param name="UserConfirmed">Fresh explicit user confirmation for this sandbox invocation.</param>
public sealed record SessionSandboxRunRequest(
    Guid SessionId,
    Guid? ConversationId,
    Guid? ProjectId,
    string LanguageKey,
    string Source,
    string SourceKind = "Manual",
    bool UserConfirmed = false)
{
    /// <summary>Optional stdout oracle supplied by the operator before running the submitted source.</summary>
    public string? ExpectedStandardOutput { get; init; }
    /// <summary>Original measured mismatch whose frozen stdout check this newly approved source must satisfy.</summary>
    public Guid? RepairOfRunId { get; init; }
    // Only the in-process preview can attribute the reviewed bytes. Transport callers supply no provenance.
    [JsonIgnore]
    internal GuestRevisionEvidence? ReviewedRevision { get; init; }
}

/// <summary>Source-free attribution for the exact Council draft submitted by the operator.</summary>
public sealed record GuestRevisionEvidence(Guid OriginalRunId, Guid CouncilRunId, string TaskSha256,
    string RouteSha256, string ModelRevisionSha256, string RevisedSourceSha256);

/// <summary>Runtime file digests verified while preparing the guest invocation.</summary>
/// <param name="ProtocolVersion">Runtime bundle protocol revision.</param>
/// <param name="GuestImageSha256">SHA-256 of the verified guest image.</param>
/// <param name="LauncherSha256">SHA-256 of the verified launcher, absent for operator overrides.</param>
public sealed record SessionSandboxRuntimeIdentity(string ProtocolVersion, string GuestImageSha256, string? LauncherSha256);

/// <summary>Terminal evidence issued by the sandbox host under the typed outcome contract.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SessionSandboxOutcomeKind>))]
public enum SessionSandboxOutcomeKind
{
    /// <summary>The process finished and its completely captured stdout matched the caller's frozen oracle.</summary>
    Verified,
    /// <summary>The process finished but its completely captured stdout differed from the caller's frozen oracle.</summary>
    OutputMismatch,
    /// <summary>The process finished without a frozen output oracle.</summary>
    CompletedUnverified,
    /// <summary>Output exceeded the bounded capture limit.</summary>
    OutputTruncated,
    /// <summary>Output streams did not finish within the host's collection deadline.</summary>
    OutputCaptureIncomplete,
    /// <summary>The launcher returned a failure without a trusted guest-versus-infrastructure classification.</summary>
    NonzeroExitUnclassified,
    /// <summary>The provider could not prepare verified inputs for the invocation.</summary>
    PreparationFailed,
    /// <summary>The host could not start the launcher process.</summary>
    LaunchFailed,
    /// <summary>The host encountered a failure while observing or managing an active launcher process.</summary>
    ExecutionFailed,
    /// <summary>The host enforced the execution deadline.</summary>
    TimedOut,
    /// <summary>The caller or application stopped the run.</summary>
    Stopped,
    /// <summary>The previous application process exited before a terminal result was saved.</summary>
    Interrupted
}

/// <summary>Backend-owned, UI-independent execution evidence. Source text is intentionally not persisted.</summary>
public sealed record SessionSandboxRunSnapshot
{
    /// <summary>Identifies the isolated run.</summary>
    public required Guid RunId { get; init; }
    /// <summary>Identifies the owning session.</summary>
    public required Guid SessionId { get; init; }
    /// <summary>Identifies the owning conversation when available.</summary>
    public Guid? ConversationId { get; init; }
    /// <summary>Identifies the associated project when available.</summary>
    public Guid? ProjectId { get; init; }
    /// <summary>Names the isolation provider.</summary>
    public required string ProviderId { get; init; }
    /// <summary>Names the selected runtime capability.</summary>
    public required string LanguageKey { get; init; }
    /// <summary>Names the guest runtime image.</summary>
    public required string Runtime { get; init; }
    /// <summary>Reports the backend run status.</summary>
    public required string Status { get; init; }
    /// <summary>Timestamp when execution was queued.</summary>
    public required DateTimeOffset StartedUtc { get; init; }
    /// <summary>Timestamp when execution finished.</summary>
    public DateTimeOffset? CompletedUtc { get; init; }
    /// <summary>Exit code returned by the guest.</summary>
    public int? ExitCode { get; init; }
    /// <summary>Bounded captured stdout evidence.</summary>
    public string StandardOutput { get; init; } = string.Empty;
    /// <summary>Bounded captured stderr evidence.</summary>
    public string StandardError { get; init; } = string.Empty;
    /// <summary>Operational error or outcome.</summary>
    public string Diagnostic { get; init; } = string.Empty;
    /// <summary>Signals when output exceeded the limit or required output could not be collected completely.</summary>
    public bool OutputTruncated { get; init; }
    /// <summary>SHA-256 of the submitted code, without persisting executable source.</summary>
    public string SourceSha256 { get; init; } = string.Empty;
    /// <summary>Decision and bounded attempt for a checked guest. Legacy and unchecked runs omit this.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CheckedGuestExecution? GuestExecution { get; init; }
    /// <summary>Present only when the submitted source exactly matched the reviewed Council draft.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GuestRevisionEvidence? ReviewedRevision { get; init; }
    /// <summary>Current repair guidance computed by the owning service when listing eligible failures.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RepairGuidance { get; init; }
    /// <summary>Verified guest files associated with the actual launch command. Legacy records can omit this.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SessionSandboxRuntimeIdentity? RuntimeIdentity { get; init; }
    /// <summary>Backend classification available on terminal receipts issued under the typed outcome contract.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SessionSandboxOutcomeKind? Outcome { get; init; }
    /// <summary>Revision of the backend's terminal outcome classification rules.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OutcomeEvaluatorRevision { get; init; }
    /// <summary>Typed host outcomes. A nonzero legacy launcher exit remains unclassified.</summary>
    public const string TypedOutcomeEvaluatorRevision = "session-sandbox-outcome-v1";
    /// <summary>Version of the stdout comparison frozen when the request was queued.</summary>
    public string? OutputEvaluatorRevision { get; init; }
    /// <summary>Digest of the operator's predeclared stdout, normalized by OutputDigest version 1.</summary>
    public string? ExpectedOutputSha256 { get; init; }
    /// <summary>Digest of the complete observed stdout when a check could be performed.</summary>
    public string? ObservedOutputSha256 { get; init; }
    /// <summary>Whether this completed zero-exit run met its output contract. Null when unmeasured.</summary>
    public bool? OutputMatchesExpected => OutputEvaluatorRevision != StdoutEvaluatorRevision || Status != "Completed" ||
        CompletedUtc is null || ExitCode != 0 || OutputTruncated || ExpectedOutputSha256 is null || ObservedOutputSha256 is null ? null :
        string.Equals(ExpectedOutputSha256, ObservedOutputSha256, StringComparison.Ordinal);

    /// <summary>Exact UTF-8 stdout, with CRLF normalized to LF and one optional terminal LF removed.</summary>
    public const string StdoutEvaluatorRevision = "stdout-sha256-v1";

    /// <summary>Source origin retained for reproducible debugging and review.</summary>
    public string SourceKind { get; init; } = "Manual";
    /// <summary>Describes the guest permissions.</summary>
    public string Permissions { get; init; } = "Guest network disabled; host filesystem mounts disabled; only submitted source is passed to the runtime.";
}
