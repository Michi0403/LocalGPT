namespace LocalGPT.BusinessObjects;

/// <summary>
/// Represents an Ollama process info application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="ProcessId">Identifier of the process to use for this operation.</param>
/// <param name="ProcessName">Process name value supplied to the Ollama process info operation and used when producing its result.</param>
/// <param name="ExecutablePath">Executable path value supplied to the Ollama process info operation and used when producing its result.</param>
public sealed record OllamaProcessInfo(
    int ProcessId,
    string ProcessName,
    string? ExecutablePath)
{
    /// <summary>Process start time used to protect a reviewed stop against PID reuse.</summary>
    public DateTime StartedAtUtc { get; init; }

    /// <summary>Network addresses where this process is listening.</summary>
    public string ListeningAddresses { get; init; } = string.Empty;

    /// <summary>Whether this listener was started by the current LocalGPT process.</summary>
    public bool IsManaged { get; init; }
}

/// <summary>
/// Represents an Ollama process status application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="IsInstalled">Value indicating whether installed should apply to this operation.</param>
/// <param name="IsRunning">Value indicating whether running should apply to this operation.</param>
/// <param name="ExecutablePath">Executable path value supplied to the Ollama process status operation and used when producing its result.</param>
/// <param name="Processes">Ollama process info dependency used by the Ollama process status workflow to provide the corresponding application capability.</param>
/// <param name="ProcessSummary">Process summary value supplied to the Ollama process status operation and used when producing its result.</param>
/// <param name="Message">Message value supplied to the Ollama process status operation and used when producing its result.</param>
/// <param name="IsResponsive">Value indicating whether the configured local Ollama HTTP runtime answered its bounded health probe.</param>
public sealed record OllamaProcessStatus(
    bool IsInstalled,
    bool IsRunning,
    string? ExecutablePath,
    IReadOnlyList<OllamaProcessInfo> Processes,
    string ProcessSummary,
    string Message,
    bool IsResponsive = false)
{
    /// <summary>Same-user socket witnessed for a store-verified HTTP pull only. Never grants process control.</summary>
    internal string? VerifiedPullSocket { get; init; }

    /// <summary>Model directory verified against the live listener or its known launch environment.</summary>
    public string? VerifiedModelDirectory { get; init; }

    /// <summary>Whether LocalGPT could enumerate the host listeners for this endpoint.</summary>
    public bool ListenerInspectionSucceeded { get; init; }

    /// <summary>True after inspection finds a free port or exactly one server owned by this LocalGPT process.</summary>
    /// <value>Used to gate Linux restart controls. The lifecycle service rechecks ownership before acting.</value>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanManageLocalListener => ListenerInspectionSucceeded && (!IsRunning || Processes is [{ IsManaged: true }]);

    /// <summary>Whether the requested lifecycle action reached its intended state.</summary>
    public bool OperationSucceeded { get; init; }
}
