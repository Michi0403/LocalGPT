using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>
/// Defines how provider benchmark profiles are generated from the caller-selected token bounds.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProviderModelBenchmarkProfileMode
{
    /// <summary>Retains the historical low-latency, balanced, CPU-control, quality and maximum profile plan.</summary>
    Adaptive,
    /// <summary>Generates an evenly distributed sequence from the configured minimums through the configured maximums.</summary>
    EvenlySpaced
}


/// <summary>
/// Defines one deterministic provider benchmark assignment. Council calibration may supply a curator-authored
/// composite task pack so the measured benchmark executes the work designed by earlier social roles instead of
/// silently replacing it with a second unrelated hard-coded task suite.
/// </summary>
public sealed class ProviderModelBenchmarkTaskDefinition
{
    /// <summary>Names the deterministic assignment in provider benchmark progress and retained measurement evidence.</summary>
    /// <value>The bounded user-visible benchmark task name.</value>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the exact assignment sent to the measured provider model.</summary>
    /// <value>The deterministic task prompt.</value>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>Gets or sets bounded semantic markers used by the lightweight deterministic quality scorer.</summary>
    /// <value>The expected answer markers; they are evidence hints rather than hidden answer text.</value>
    public List<string> ExpectedTokens { get; set; } = [];

    /// <summary>Gets or sets whether the complete response must itself be a JSON object.</summary>
    /// <value><see langword="true"/> when a whole-response JSON parse is part of the task contract.</value>
    public bool ExpectJson { get; set; }

    /// <summary>Gets or sets the number of numbered Task N sections expected in a composite assignment.</summary>
    /// <value>Zero for ordinary tasks; otherwise the expected number of independently answered sections.</value>
    public int ExpectedSectionCount { get; set; }

    /// <summary>Gets or sets whether a composite answer must contain at least one valid embedded JSON object.</summary>
    /// <value><see langword="true"/> when one section of the composite task requires structured JSON.</value>
    public bool RequireEmbeddedJsonObject { get; set; }

    /// <summary>Gets or sets whether a generic capability refusal should receive one bounded corrective retry.</summary>
    /// <value><see langword="true"/> only for trusted maintained benchmark assignments that are known to be solvable as text/reasoning work.</value>
    public bool EnforceRoleExecution { get; set; }

    internal IReadOnlyDictionary<string, JsonElement>? ExpectedJson { get; init; }
}

/// <summary>
/// Represents the input contract for provider model benchmark, carrying the values a caller supplies to the corresponding application operation.
/// </summary>
public sealed class ProviderModelBenchmarkRequest
{
    /// <summary>
    /// Gets or sets the stable run identifier used to identify or correlate this provider model benchmark instance with related application state.
    /// </summary>
    /// <value>The run identifier value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public Guid RunId { get; set; } = Guid.NewGuid();
    /// <summary>
    /// Gets or sets the targets collection maintained or exposed by this provider model benchmark instance for downstream processing.
    /// </summary>
    /// <value>The targets value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public List<ProviderModelReference> Targets { get; set; } = [];

    /// <summary>Explicit settings selected in a single model card. Empty keeps the original benchmark plan.</summary>
    public OllamaThinkingChoice[] ThinkingChoices { get; set; } = [];
    /// <summary>
    /// Gets or sets the council reviewers collection maintained or exposed by this provider model benchmark instance for downstream processing.
    /// </summary>
    /// <value>The council reviewers value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public List<ProviderModelReference> CouncilReviewers { get; set; } = [];
    /// <summary>
    /// Gets or sets the max profiles per model value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The max profiles per model value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public int MaxProfilesPerModel { get; set; } = 5;
    /// <summary>
    /// Gets or sets how benchmark profiles are generated. Adaptive retains the historical named profiles; EvenlySpaced divides the configured token interval into the requested number of steps.
    /// </summary>
    /// <value>The profile generation mode used by the provider benchmark.</value>
    public ProviderModelBenchmarkProfileMode ProfileMode { get; set; } = ProviderModelBenchmarkProfileMode.Adaptive;

    /// <summary>Gets or sets optional user-facing labels for generated profile points in measurement order.</summary>
    /// <value>Caller-configured labels; empty values retain the benchmark engine's generated names.</value>
    public List<string> ProfileNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the smallest context window used by evenly spaced profile generation.
    /// </summary>
    /// <value>The lower context-token endpoint for evenly spaced profile generation.</value>
    public int MinimumContextTokens { get; set; } = 2048;
    /// <summary>
    /// Gets or sets the smallest output budget used by evenly spaced profile generation.
    /// </summary>
    /// <value>The lower output-token endpoint for evenly spaced profile generation.</value>
    public int MinimumOutputTokens { get; set; } = 128;
    /// <summary>
    /// Gets or sets whether Ollama benchmarks add an explicit CPU-only control profile in addition to the generated performance profiles.
    /// </summary>
    /// <value><see langword="true"/> when the CPU-only control should be measured.</value>
    public bool IncludeCpuSafeControl { get; set; } = true;
    /// <summary>
    /// Gets or sets whether the benchmark may stop after consecutive profiles fail to improve by the configured threshold.
    /// </summary>
    /// <value><see langword="true"/> when improvement-based early stopping is enabled.</value>
    public bool StopWhenImprovementStalls { get; set; } = true;
    /// <summary>
    /// Gets or sets the max tasks value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The max tasks value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public int MaxTasks { get; set; } = 3;

    /// <summary>An optional user-authored NUTS assessment with its own case limit.</summary>
    public NutsBenchmarkScenario? NutsScenario { get; set; }
    /// <summary>
    /// Gets or sets the max council reviewers value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The max council reviewers value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public int MaxCouncilReviewers { get; set; } = 3;

    /// <summary>Number of independent valid reviews required before the recommendation can be applied.</summary>
    public int MinimumIndependentReviews { get; set; }
    /// <summary>
    /// Gets or sets the max seconds per call value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The max seconds per call value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public int MaxSecondsPerCall { get; set; } = 180;
    /// <summary>
    /// Gets or sets the improvement threshold percent value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The improvement threshold percent value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public double ImprovementThresholdPercent { get; set; } = 5d;
    /// <summary>
    /// Gets or sets the maximum context tokens value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The maximum context tokens value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public int MaximumContextTokens { get; set; } = 32768;
    /// <summary>
    /// Gets or sets the maximum output tokens value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The maximum output tokens value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public int MaximumOutputTokens { get; set; } = 1024;
    /// <summary>
    /// Gets or sets a value indicating whether council review applies to the provider model benchmark state.
    /// </summary>
    /// <value>The include council review value exposed by <see cref="ProviderModelBenchmarkRequest"/>.</value>
    public bool IncludeCouncilReview { get; set; } = true;

    /// <summary>Gets or sets an optional caller-supplied deterministic task set. Embedded Council calibration uses this to execute the consolidated Task Curator contract.</summary>
    /// <value>The task definitions, or an empty list to use LocalGPT's maintained standalone benchmark tasks.</value>
    [JsonIgnore]
    public List<ProviderModelBenchmarkTaskDefinition> TaskDefinitions { get; set; } = [];

    /// <summary>Gets or sets the number of consecutive all-task profile failures after which a target should stop escalating token settings.</summary>
    /// <value>Zero disables failure-based early stop; otherwise the bounded consecutive failure count.</value>
    public int StopAfterConsecutiveProfileFailures { get; set; }

    /// <summary>Gets or sets how many same-provider retries a measured task may use after the stream repetition watchdog stops runaway generation.</summary>
    /// <value>A bounded retry count from zero through eight. Embedded Council calibration supplies the configured social-team member recovery attempt count.</value>
    public int RepetitionRecoveryAttempts { get; set; } = 1;

    /// <summary>Optional maximum number of application-level subject sends for a task, including all corrective and watchdog retries.</summary>
    public int? MaximumSubjectAttempts { get; set; }

    /// <summary>Gets or sets whether this benchmark owns a standalone live-session entry. Embedded Council calibration sets this to false so the parent Council remains authoritative.</summary>
    /// <value><see langword="true"/> for the historical standalone benchmark behavior; otherwise the caller owns live-session presentation and cancellation.</value>
    public bool OwnLiveSession { get; set; } = true;

    /// <summary>Notifies the initiating UI after this standalone run is available for attachment.</summary>
    internal Func<Guid, Task>? LiveSessionStarted { get; init; }

    // Embedded workers forward their evidence to the owner of the shared run archive.
    internal Action<ProviderModelBenchmarkReport>? CollectEvidence { get; init; }

    /// <summary>Gets or sets an optional user-visible progress callback used when the benchmark is embedded inside another supervised workflow.</summary>
    /// <value>The progress callback, or null when only the benchmark's own live session should receive progress.</value>
    [JsonIgnore]
    public Action<string>? ProgressMessage { get; set; }

    /// <summary>Gets or sets an optional raw provider-stream callback. Unlike progress messages, fragments are forwarded unchanged so token spacing, thinking disclosures and provider trace blocks remain reconstructable.</summary>
    /// <value>The raw stream callback, or null when the caller does not own a provider-stream surface.</value>
    [JsonIgnore]
    public Action<string>? ProviderStream { get; set; }
}

/// <summary>
/// Describes a DXFunction request that invokes the same provider-qualified benchmark service used by the Chat configuration UI, without coupling the benchmark engine to a particular transport or Council workflow.
/// </summary>
public sealed class ProviderModelBenchmarkFunctionRequest
{
    /// <summary>Gets or sets exact provider-qualified selection keys to benchmark. Each key retains provider, endpoint and model identity so same-named models on different hosts remain distinct.</summary>
    /// <value>The authoritative provider model identities selected by the caller.</value>
    public List<string> ModelSelectionKeys { get; set; } = [];

    /// <summary>Gets or sets whether every currently discovered, installed and benchmark-capable provider model should be used when no explicit model selection keys are supplied.</summary>
    /// <value><see langword="true"/> only when the caller deliberately requests all currently discovered models.</value>
    public bool AllDiscoveredModels { get; set; }

    /// <summary>Gets or sets exact provider-qualified reviewer identities. An empty list lets LocalGPT rank available reviewers and prefer capable general/code models such as gpt-oss:20b.</summary>
    /// <value>The optional reviewer pool; provider identity remains authoritative.</value>
    public List<string> ReviewerSelectionKeys { get; set; } = [];

    /// <summary>Gets or sets the number of generated profile points per model. The value is policy-driven by the caller rather than truncated to a product-specific model/profile ceiling.</summary>
    /// <value>The positive number of token profiles generated for each target.</value>
    public int ProfileSteps { get; set; } = 5;

    /// <summary>Gets or sets how token profiles are generated between the configured lower and upper bounds.</summary>
    /// <value>The benchmark profile-generation strategy.</value>
    public ProviderModelBenchmarkProfileMode ProfileMode { get; set; } = ProviderModelBenchmarkProfileMode.EvenlySpaced;

    /// <summary>Gets or sets the context-token lower endpoint used by evenly spaced profile generation.</summary>
    /// <value>The smallest requested context window for the stepping plan.</value>
    public int MinimumContextTokens { get; set; } = 2048;

    /// <summary>Gets or sets the output-token lower endpoint used by evenly spaced profile generation.</summary>
    /// <value>The smallest requested output budget for the stepping plan.</value>
    public int MinimumOutputTokens { get; set; } = 128;

    /// <summary>Gets or sets the context-token upper endpoint reached by the final generated profile.</summary>
    /// <value>The requested maximum context window.</value>
    public int MaximumContextTokens { get; set; } = 32768;

    /// <summary>Gets or sets the output-token upper endpoint reached by the final generated profile.</summary>
    /// <value>The requested maximum output budget.</value>
    public int MaximumOutputTokens { get; set; } = 1024;

    /// <summary>Gets or sets the number of deterministic benchmark tasks evaluated for each generated profile.</summary>
    /// <value>The requested deterministic task count.</value>
    public int TasksPerProfile { get; set; } = 3;

    /// <summary>Gets or sets the maximum duration allowed for an individual provider request before that measurement is treated as timed out.</summary>
    /// <value>The timeout in seconds for one provider call.</value>
    public int TimeoutSeconds { get; set; } = 180;

    /// <summary>Gets or sets the number of independent Council reviewers asked to inspect each target's best empirical profile.</summary>
    /// <value>The requested reviewer count; zero disables Council review.</value>
    public int ReviewersPerRecommendation { get; set; } = 2;

    /// <summary>Gets or sets whether adaptive Ollama plans should include an explicit CPU-only control measurement.</summary>
    /// <value><see langword="true"/> when the legacy adaptive plan should include its CPU control.</value>
    public bool IncludeCpuSafeControl { get; set; } = true;

    /// <summary>Gets or sets whether a model may stop before its final profile after consecutive profiles fail to improve by the configured threshold.</summary>
    /// <value><see langword="true"/> when improvement-based early stopping is explicitly enabled.</value>
    public bool StopWhenImprovementStalls { get; set; }

    /// <summary>Gets or sets the percentage improvement required to reset the optional consecutive non-improvement counter.</summary>
    /// <value>The comparison threshold used only when improvement-based early stopping is enabled.</value>
    public double ImprovementThresholdPercent { get; set; } = 5d;

    /// <summary>Gets or sets an optional user-visible name for the stored performance profile.</summary>
    /// <value>The requested name, or an empty string to let LocalGPT derive one from the benchmark run.</value>
    public string PerformancePresetName { get; set; } = string.Empty;
}

/// <summary>
/// Represents a provider model benchmark report application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public sealed class ProviderModelBenchmarkReport
{
    /// <summary>Maximum application-level sends per profile and task across this direct run and its continuations.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaximumSubjectAttempts { get; set; }

    /// <summary>Installed revisions recorded under the direct writer lease. Absent for older plans.</summary>
    public Dictionary<string, string>? DirectRouteRevisions { get; set; }

    /// <summary>Maps this isolated continuation to the original profile and task ordinals.</summary>
    public DirectBenchmarkParent? DirectParent { get; set; }

    /// <summary>The bounded progress transcript retained at the end of a standalone benchmark.</summary>
    public string? LiveTranscript { get; set; }

    /// <summary>Execution path used by this report. Older reports without this field retain an unknown mode.</summary>
    public string? ExecutionKind { get; set; }

    /// <summary>Direct-provider routes requested before capability filtering.</summary>
    public List<string>? RequestedTargets { get; set; }

    /// <summary>Provider-qualified routes admitted to the measurement plan.</summary>
    public List<string>? EffectiveTargets { get; set; }

    /// <summary>Requested routes without a benchmark-capable provider reference.</summary>
    public List<string>? BlockedTargets { get; set; }

    /// <summary>Council run that owns a calibration plan, when applicable.</summary>
    public Guid? OwningCouncilRunId { get; set; }

    /// <summary>Recorded run disposition. Historical archives without one remain unknown.</summary>
    public ProviderBenchmarkRunDisposition? Disposition { get; set; }

    /// <summary>Ordered cases scheduled per admitted profile before any early-stop rules apply.</summary>
    public List<string>? PlannedTasksPerProfile { get; set; }

    /// <summary>Per-route measurement profiles frozen before dispatch.</summary>
    public List<ProviderBenchmarkPlannedProfile>? PlannedProfiles { get; set; }

    /// <summary>Task artifacts recovered alongside this report without changing its historical counts.</summary>
    public List<ProviderBenchmarkUnlinkedTask>? UnlinkedTasks { get; set; }

    /// <summary>
    /// Gets or sets the stable run identifier used to identify or correlate this provider model benchmark report instance with related application state.
    /// </summary>
    /// <value>The run identifier value exposed by <see cref="ProviderModelBenchmarkReport"/>.</value>
    public Guid RunId { get; set; } = Guid.NewGuid();
    /// <summary>
    /// Gets or sets the started at UTC associated with this provider model benchmark report state, using the time semantics implied by the member name.
    /// </summary>
    /// <value>The started at UTC value exposed by <see cref="ProviderModelBenchmarkReport"/>.</value>
    public DateTimeOffset StartedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>
    /// Gets or sets the completed at UTC associated with this provider model benchmark report state, using the time semantics implied by the member name.
    /// </summary>
    /// <value>The completed at UTC value exposed by <see cref="ProviderModelBenchmarkReport"/>.</value>
    public DateTimeOffset CompletedAtUtc { get; set; }
    /// <summary>
    /// Gets or sets the targets collection maintained or exposed by this provider model benchmark report instance for downstream processing.
    /// </summary>
    /// <value>The targets value exposed by <see cref="ProviderModelBenchmarkReport"/>.</value>
    public List<ProviderModelBenchmarkTargetResult> Targets { get; set; } = [];
    /// <summary>
    /// Gets or sets the council members collection maintained or exposed by this provider model benchmark report instance for downstream processing.
    /// </summary>
    /// <value>The council members value exposed by <see cref="ProviderModelBenchmarkReport"/>.</value>
    public List<string> CouncilMembers { get; set; } = [];
    /// <summary>
    /// Gets or sets the warnings collection maintained or exposed by this provider model benchmark report instance for downstream processing.
    /// </summary>
    /// <value>The warnings value exposed by <see cref="ProviderModelBenchmarkReport"/>.</value>
    public List<string> Warnings { get; set; } = [];

    /// <summary>The name of the NUTS scenario measured by this report.</summary>
    public string NutsScenarioName { get; set; } = string.Empty;

    /// <summary>Scenario identity captured before dispatch. Older reports may omit it.</summary>
    public NutsBenchmarkScenarioIdentity? NutsScenarioIdentity { get; set; }

    // Practice variants include answer keys. Never serialize them into benchmark evidence or exports.
    internal NutsDifficultyPlan? Difficulty { get; set; }

    /// <summary>Fingerprint of the held-out case definitions and answer keys.</summary>
    public string NutsHeldOutScenarioSha256 { get; set; } = string.Empty;

    /// <summary>Per-case task and family identities recorded at dispatch. Older archives have no calibration index.</summary>
    public List<NutsCalibrationCase>? NutsCalibrationCases { get; set; }

    /// <summary>Case-level role evidence for each measured provider and profile.</summary>
    public List<NutsRoleEvidence> NutsRoleEvidence { get; set; } = [];

    /// <summary>Models that passed every measured case for a configured role on one profile.</summary>
    public List<NutsRoleEvidence> NutsRoleRecommendations { get; set; } = [];
    /// <summary>
    /// Gets or sets the stable applied preset identifier used to identify or correlate this provider model benchmark report instance with related application state.
    /// </summary>
    /// <value>The applied preset identifier value exposed by <see cref="ProviderModelBenchmarkReport"/>.</value>
    public Guid? AppliedPresetId { get; set; }
    /// <summary>
    /// Gets or sets the applied preset name value that forms part of the provider model benchmark report state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The applied preset name value exposed by <see cref="ProviderModelBenchmarkReport"/>.</value>
    public string AppliedPresetName { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the durable hardware-spooler performance profile identifier created from this benchmark.
    /// </summary>
    /// <value>The persisted performance preset identifier, when the benchmark result has been stored.</value>
    public Guid? AppliedPerformancePresetId { get; set; }
    /// <summary>
    /// Gets or sets the user-visible hardware-spooler performance profile name created from this benchmark.
    /// </summary>
    /// <value>The persisted performance preset name, or an empty string until it has been stored.</value>
    public string AppliedPerformancePresetName { get; set; } = string.Empty;
}

/// <summary>A durable task paired with the provider and profile recorded when its evidence was saved.</summary>
public sealed record ProviderBenchmarkUnlinkedTask(
    string TargetSelectionKey, string ProfileName, int TaskOrdinal, ProviderModelBenchmarkTaskResult Task);

/// <summary>One planned profile and its parameter bounds for an exact provider route.</summary>
public sealed record ProviderBenchmarkPlannedProfile(
    string TargetSelectionKey, string ProfileName, int ContextTokens, int OutputTokens, int? OllamaNumGpu);

/// <summary>Describes execution of the run, independently of individual task outcomes.</summary>
public enum ProviderBenchmarkRunDisposition
{
    /// <summary>The run owner is still active.</summary>
    Running,
    /// <summary>Execution reached its normal terminal path.</summary>
    Completed,
    /// <summary>The run owner observed cancellation.</summary>
    Cancelled,
    /// <summary>The run owner observed an unexpected execution failure.</summary>
    Failed,
    /// <summary>A saved plan survived without a terminal report or active owner.</summary>
    Interrupted
}

/// <summary>
/// Represents the outcome of provider model benchmark target, carrying the data and status produced by the corresponding application operation.
/// </summary>
public sealed class ProviderModelBenchmarkTargetResult
{
    /// <summary>
    /// Gets or sets the model value that forms part of the provider model benchmark target state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The model value exposed by <see cref="ProviderModelBenchmarkTargetResult"/>.</value>
    public ProviderModelReference Model { get; set; } = new();

    /// <summary>Provider revision confirmed unchanged across the held-out benchmark.</summary>
    public string VerifiedRevisionDigest { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the profiles collection maintained or exposed by this provider model benchmark target instance for downstream processing.
    /// </summary>
    /// <value>The profiles value exposed by <see cref="ProviderModelBenchmarkTargetResult"/>.</value>
    public List<ProviderModelBenchmarkProfileResult> Profiles { get; set; } = [];
    /// <summary>
    /// Gets or sets the recommendation value that forms part of the provider model benchmark target state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The recommendation value exposed by <see cref="ProviderModelBenchmarkTargetResult"/>.</value>
    public ProviderModelBenchmarkRecommendation Recommendation { get; set; } = new();
    /// <summary>
    /// Gets or sets the council reviews collection maintained or exposed by this provider model benchmark target instance for downstream processing.
    /// </summary>
    /// <value>The council reviews value exposed by <see cref="ProviderModelBenchmarkTargetResult"/>.</value>
    public List<ProviderModelCouncilReview> CouncilReviews { get; set; } = [];
    /// <summary>
    /// Gets or sets a value indicating whether stopped because improvement was below threshold applies to the provider model benchmark target state.
    /// </summary>
    /// <value>The stopped because improvement was below threshold value exposed by <see cref="ProviderModelBenchmarkTargetResult"/>.</value>
    public bool StoppedBecauseImprovementWasBelowThreshold { get; set; }
    /// <summary>
    /// Gets or sets the error value that forms part of the provider model benchmark target state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The error value exposed by <see cref="ProviderModelBenchmarkTargetResult"/>.</value>
    public string Error { get; set; } = string.Empty;
}

/// <summary>
/// Represents the outcome of provider model benchmark profile, carrying the data and status produced by the corresponding application operation.
/// </summary>
public sealed class ProviderModelBenchmarkProfileResult
{
    /// <summary>Original hardware tier when the evidence name includes a thinking setting.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HardwareProfileName { get; set; }

    /// <summary>Exact advertised thinking value requested for every subject task in this profile.</summary>
    public OllamaThinkingChoice? ThinkingEffort { get; set; }

    /// <summary>
    /// Gets or sets the profile name value that forms part of the provider model benchmark profile state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The profile name value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public string ProfileName { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the context tokens value that forms part of the provider model benchmark profile state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The context tokens value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public int ContextTokens { get; set; }
    /// <summary>
    /// Gets or sets the output tokens value that forms part of the provider model benchmark profile state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The output tokens value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public int OutputTokens { get; set; }
    /// <summary>
    /// Gets or sets the Ollama num GPU value that forms part of the provider model benchmark profile state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The Ollama num GPU value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public int? OllamaNumGpu { get; set; }
    /// <summary>
    /// Gets or sets the score value that forms part of the provider model benchmark profile state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The score value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public double Score { get; set; }
    /// <summary>
    /// Gets or sets the average tokens per second value that forms part of the provider model benchmark profile state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The average tokens per second value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public double AverageTokensPerSecond { get; set; }
    /// <summary>
    /// Gets or sets the average quality score value that forms part of the provider model benchmark profile state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The average quality score value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public double AverageQualityScore { get; set; }
    /// <summary>
    /// Gets or sets the average total milliseconds value that forms part of the provider model benchmark profile state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The average total milliseconds value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public double AverageTotalMilliseconds { get; set; }
    /// <summary>
    /// Gets or sets the tasks collection maintained or exposed by this provider model benchmark profile instance for downstream processing.
    /// </summary>
    /// <value>The tasks value exposed by <see cref="ProviderModelBenchmarkProfileResult"/>.</value>
    public List<ProviderModelBenchmarkTaskResult> Tasks { get; set; } = [];
}

/// <summary>
/// Represents the outcome of provider model benchmark task, carrying the data and status produced by the corresponding application operation.
/// </summary>
public sealed class ProviderModelBenchmarkTaskResult
{
    /// <summary>Frozen route and settings of this task, when recorded by the execution owner.</summary>
    public ProviderBenchmarkPlannedProfile? PlannedProfile { get; set; }

    /// <summary>Individual subject sends in dispatch order. Historical totals do not imply individual receipts.</summary>
    public List<ProviderBenchmarkAttempt>? Attempts { get; set; }

    /// <summary>Whether the provider returned a completed stream. Null in legacy evidence.</summary>
    public bool? ResponseCompleted { get; set; }

    /// <summary>Verdict of a deterministic answer check. Null when unmeasured or only heuristic scoring was available.</summary>
    public bool? AnswerCorrect { get; set; }

    /// <summary>Typed disposition of an unsuccessful measurement. Null in legacy evidence.</summary>
    public ProviderBenchmarkTaskFailure? Failure { get; set; }

    /// <summary>Whether a completed NUTS response contained a single JSON object with unique keys. Null when unmeasured or outside a NUTS scenario.</summary>
    public bool? NutsResponseFormatValid { get; set; }

    /// <summary>Whether a completed NUTS response matched the scenario answer key. Null when unmeasured or outside a NUTS scenario.</summary>
    public bool? NutsAnswerCorrect { get; set; }

    /// <summary>
    /// Gets or sets the task name value that forms part of the provider model benchmark task state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The task name value exposed by <see cref="ProviderModelBenchmarkTaskResult"/>.</value>
    public string TaskName { get; set; } = string.Empty;
    /// <summary>Gets or sets the number of actual provider requests issued for this measured task, including the single bounded corrective retry when used.</summary>
    /// <value>The provider-call attempt count retained as benchmark provenance.</value>
    public int AttemptCount { get; set; }
    /// <summary>
    /// Gets or sets a value indicating whether the operation succeeded applies to the provider model benchmark task state.
    /// </summary>
    /// <value>The succeeded value exposed by <see cref="ProviderModelBenchmarkTaskResult"/>.</value>
    public bool Succeeded { get; set; }
    /// <summary>
    /// Gets or sets the quality score value that forms part of the provider model benchmark task state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The quality score value exposed by <see cref="ProviderModelBenchmarkTaskResult"/>.</value>
    public double QualityScore { get; set; }
    /// <summary>
    /// Gets or sets the tokens per second value that forms part of the provider model benchmark task state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The tokens per second value exposed by <see cref="ProviderModelBenchmarkTaskResult"/>.</value>
    public double TokensPerSecond { get; set; }
    /// <summary>
    /// Gets or sets the total milliseconds value that forms part of the provider model benchmark task state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The total milliseconds value exposed by <see cref="ProviderModelBenchmarkTaskResult"/>.</value>
    public long TotalMilliseconds { get; set; }
    /// <summary>Milliseconds until the first non-status provider text in the last attempted request; includes cold model loading and prompt evaluation.</summary>
    /// <value>Observed first-text latency, or zero when the provider never produced content. It is not an Ollama-native load-duration metric.</value>
    public long FirstProviderTextMilliseconds { get; set; }
    /// <summary>Approximate final-answer text throughput after the first provider fragment, excluding the initial wait.</summary>
    /// <value>An estimated, not provider-reported, number of visible output tokens per generation second.</value>
    public double EstimatedGenerationTokensPerSecond { get; set; }
    /// <summary>
    /// Gets or sets the response preview value that forms part of the provider model benchmark task state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The response preview value exposed by <see cref="ProviderModelBenchmarkTaskResult"/>.</value>
    public string ResponsePreview { get; set; } = string.Empty;
    /// <summary>Gets or sets the bounded benchmark assignment retained with the measurement so a developer can inspect what the subject actually received.</summary>
    /// <value>The task prompt evidence retained by the benchmark report.</value>
    public string TaskPrompt { get; set; } = string.Empty;
    /// <summary>Gets or sets whether <see cref="TaskPrompt"/> was windowed because it exceeded the benchmark report evidence limit.</summary>
    /// <value><see langword="true"/> when older middle prompt content was omitted from the report projection.</value>
    public bool TaskPromptTruncated { get; set; }
    /// <summary>Gets or sets the bounded provider stream captured from the actual measurement, including provider-visible thinking/status/function trace markup when supplied.</summary>
    /// <value>The user-auditable provider stream retained by the benchmark report.</value>
    public string ProviderTrace { get; set; } = string.Empty;
    /// <summary>Gets or sets whether <see cref="ProviderTrace"/> was windowed because it exceeded the benchmark report evidence limit.</summary>
    /// <value><see langword="true"/> when older middle provider-stream content was omitted from the report projection.</value>
    public bool ProviderTraceTruncated { get; set; }
    /// <summary>Gets or sets the bounded visible final answer that was actually scored for this benchmark task.</summary>
    /// <value>The final task result after LocalGPT removes thinking/status wrappers from the provider stream.</value>
    public string ResponseText { get; set; } = string.Empty;
    /// <summary>Gets or sets whether <see cref="ResponseText"/> was windowed because it exceeded the benchmark report evidence limit.</summary>
    /// <value><see langword="true"/> when older middle final-answer content was omitted from the report projection.</value>
    public bool ResponseTextTruncated { get; set; }
    /// <summary>Gets or sets the durable LocalGPT benchmark-evidence artifact identifier for this exact measured task.</summary>
    /// <value>A LocalGPT-owned relative artifact identifier, or an empty string if durable evidence could not be written.</value>
    public string EvidenceArtifactId { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the error value that forms part of the provider model benchmark task state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The error value exposed by <see cref="ProviderModelBenchmarkTaskResult"/>.</value>
    public string Error { get; set; } = string.Empty;
}

/// <summary>Separates benchmark answer failures from provider and execution failures.</summary>
public enum ProviderBenchmarkTaskFailure
{
    NoAnswer,
    WrongAnswer,
    ResponseCriteriaUnmet,
    Cancelled,
    TimedOut,
    RepetitionStopped,
    ProviderHttpFailure,
    ProviderConnectionFailure,
    ProviderFailure,
    /// <summary>The visible answer did not supply the required JSON object. No content claim was evaluated.</summary>
    InvalidResponseFormat
}

/// <summary>One actual subject request and its observed outcome before any same-case retry.</summary>
public sealed record ProviderBenchmarkAttempt(int Ordinal, DateTimeOffset StartedUtc, long ElapsedMilliseconds,
    ProviderBenchmarkTaskFailure? Failure, bool? AnswerCorrect, bool Completed = true);

/// <summary>
/// Describes one durable benchmark report stored under the LocalGPT user-data directory.
/// </summary>
public sealed class ProviderModelBenchmarkStoredEvidence
{
    /// <summary>Gets or sets the benchmark run identifier represented by this archive.</summary>
    /// <value>The run identifier value exposed by <see cref="ProviderModelBenchmarkStoredEvidence"/>.</value>
    public Guid RunId { get; set; }

    /// <summary>Gets or sets when the durable report archive was last written.</summary>
    /// <value>The stored at UTC value exposed by <see cref="ProviderModelBenchmarkStoredEvidence"/>.</value>
    public DateTimeOffset StoredAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the byte length that quantifies the associated provider model benchmark stored evidence data.
    /// </summary>
    /// <value>The byte length value exposed by <see cref="ProviderModelBenchmarkStoredEvidence"/>.</value>
    public long ByteLength { get; set; }
}

/// <summary>
/// Versioned durable wrapper for a completed or gracefully stopped provider benchmark report.
/// </summary>
public sealed class ProviderModelBenchmarkEvidenceArchive
{
    /// <summary>Gets or sets the archive schema version used for forward-compatible local evidence loading.</summary>
    /// <value>The schema version value exposed by <see cref="ProviderModelBenchmarkEvidenceArchive"/>.</value>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>
    /// Gets or sets the stored at UTC associated with this provider model benchmark evidence archive state, using the time semantics implied by the member name.
    /// </summary>
    /// <value>The stored at UTC value exposed by <see cref="ProviderModelBenchmarkEvidenceArchive"/>.</value>
    public DateTimeOffset StoredAtUtc { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Gets or sets the provider benchmark report, including bounded UI projections and references to full task evidence artifacts.</summary>
    /// <value>The report value exposed by <see cref="ProviderModelBenchmarkEvidenceArchive"/>.</value>
    public ProviderModelBenchmarkReport Report { get; set; } = new();
}

/// <summary>
/// Durable full-fidelity evidence for one measured provider benchmark task. This payload is loaded only on demand so very large
/// reasoning/final-answer streams do not become part of the recurrent Blazor render tree.
/// </summary>
public sealed class ProviderModelBenchmarkTaskEvidenceArchive
{
    /// <inheritdoc cref="ProviderModelBenchmarkTaskResult.PlannedProfile"/>
    public ProviderBenchmarkPlannedProfile? PlannedProfile { get; set; }

    /// <inheritdoc cref="ProviderModelBenchmarkTaskResult.Attempts"/>
    public List<ProviderBenchmarkAttempt>? Attempts { get; set; }
    /// <inheritdoc cref="ProviderModelBenchmarkTaskResult.ResponseCompleted"/>
    public bool? ResponseCompleted { get; set; }

    /// <inheritdoc cref="ProviderModelBenchmarkTaskResult.AnswerCorrect"/>
    public bool? AnswerCorrect { get; set; }

    /// <inheritdoc cref="ProviderModelBenchmarkTaskResult.Failure"/>
    public ProviderBenchmarkTaskFailure? Failure { get; set; }

    /// <summary>Records the NUTS response format assessment when a scenario response completed.</summary>
    public bool? NutsResponseFormatValid { get; set; }

    /// <summary>Records the NUTS answer-key assessment when a scenario response completed.</summary>
    public bool? NutsAnswerCorrect { get; set; }

    /// <summary>
    /// Gets or sets the schema version value that forms part of the provider model benchmark task evidence archive state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The schema version value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>
    /// Gets or sets the stable run identifier used to identify or correlate this provider model benchmark task evidence archive instance with related application state.
    /// </summary>
    /// <value>The run identifier value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public Guid RunId { get; set; }

    /// <summary>
    /// Gets or sets the captured at UTC associated with this provider model benchmark task evidence archive state, using the time semantics implied by the member name.
    /// </summary>
    /// <value>The captured at UTC value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public DateTimeOffset CapturedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Gets or sets the stable target stable identifier used to identify or correlate this provider model benchmark task evidence archive instance with related application state.
    /// </summary>
    /// <value>The target stable identifier value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public string TargetStableId { get; set; } = string.Empty;

    /// <summary>Gets or sets the provider-qualified target identity shown to developers.</summary>
    /// <value>The target selection key value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public string TargetSelectionKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the profile name value that forms part of the provider model benchmark task evidence archive state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The profile name value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public string ProfileName { get; set; } = string.Empty;

    /// <summary>Gets or sets the one-based task ordinal within the measured profile.</summary>
    /// <value>The task ordinal value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public int TaskOrdinal { get; set; }

    /// <summary>
    /// Gets or sets the task name value that forms part of the provider model benchmark task evidence archive state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The task name value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public string TaskName { get; set; } = string.Empty;

    /// <summary>Gets or sets the exact task assignment sent to the provider model.</summary>
    /// <value>The task prompt value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public string TaskPrompt { get; set; } = string.Empty;

    /// <summary>Gets or sets the complete provider stream captured for this task, including exposed thinking/function/status trace.</summary>
    /// <value>The provider trace value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public string ProviderTrace { get; set; } = string.Empty;

    /// <summary>Gets or sets the complete visible final answer that benchmark scoring consumed.</summary>
    /// <value>The response text value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public string ResponseText { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the task satisfied the deterministic benchmark contract.</summary>
    /// <value>The succeeded value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public bool Succeeded { get; set; }

    /// <summary>
    /// Gets or sets the quality score value that forms part of the provider model benchmark task evidence archive state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The quality score value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public double QualityScore { get; set; }

    /// <summary>
    /// Gets or sets the tokens per second value that forms part of the provider model benchmark task evidence archive state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The tokens per second value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public double TokensPerSecond { get; set; }

    /// <summary>
    /// Gets or sets the total milliseconds value that forms part of the provider model benchmark task evidence archive state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The total milliseconds value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public long TotalMilliseconds { get; set; }

    /// <summary>
    /// Gets or sets the attempt count that quantifies the associated provider model benchmark task evidence archive data.
    /// </summary>
    /// <value>The attempt count value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public int AttemptCount { get; set; }

    /// <summary>Gets or sets any provider/measurement error retained with the full evidence.</summary>
    /// <value>The error value exposed by <see cref="ProviderModelBenchmarkTaskEvidenceArchive"/>.</value>
    public string Error { get; set; } = string.Empty;
}

/// <summary>
/// Represents a provider model council review application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public sealed class ProviderModelCouncilReview
{
    /// <summary>Validation or execution result. Legacy reviewer rows have no recorded validation.</summary>
    public ProviderBenchmarkReviewDisposition? Disposition { get; set; }

    /// <summary>Whether the application issued a provider request for this attempt.</summary>
    public bool ProviderCallAttempted { get; set; }

    /// <summary>Complete task evidence referenced by this review attempt.</summary>
    public List<string>? EvidenceArtifactIds { get; set; }

    /// <summary>
    /// Gets or sets the reviewer value that forms part of the provider model council review state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The reviewer value exposed by <see cref="ProviderModelCouncilReview"/>.</value>
    public ProviderModelReference Reviewer { get; set; } = new();
    /// <summary>
    /// Gets or sets the quality score value that forms part of the provider model council review state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The quality score value exposed by <see cref="ProviderModelCouncilReview"/>.</value>
    public double QualityScore { get; set; }
    /// <summary>
    /// Gets or sets the reliability score value that forms part of the provider model council review state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The reliability score value exposed by <see cref="ProviderModelCouncilReview"/>.</value>
    public double ReliabilityScore { get; set; }
    /// <summary>
    /// Gets or sets the recommended context tokens value that forms part of the provider model council review state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The recommended context tokens value exposed by <see cref="ProviderModelCouncilReview"/>.</value>
    public int RecommendedContextTokens { get; set; }
    /// <summary>
    /// Gets or sets the recommended output tokens value that forms part of the provider model council review state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The recommended output tokens value exposed by <see cref="ProviderModelCouncilReview"/>.</value>
    public int RecommendedOutputTokens { get; set; }
    /// <summary>
    /// Gets or sets the rationale value that forms part of the provider model council review state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The rationale value exposed by <see cref="ProviderModelCouncilReview"/>.</value>
    public string Rationale { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the error value that forms part of the provider model council review state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The error value exposed by <see cref="ProviderModelCouncilReview"/>.</value>
    public string Error { get; set; } = string.Empty;
}

/// <summary>Separates valid independent reviews from invalid, blocked, and unavailable ones.</summary>
public enum ProviderBenchmarkReviewDisposition
{
    /// <summary>All required fields passed the review contract.</summary>
    Valid,
    /// <summary>The response was malformed or failed a field check.</summary>
    InvalidResponse,
    /// <summary>The subject was proposed as its own reviewer.</summary>
    SelfReview,
    /// <summary>The required evidence could not fit within the bounded review request.</summary>
    EvidenceUnavailable,
    /// <summary>The individual reviewer call reached its time limit.</summary>
    TimedOut,
    /// <summary>The reviewer request failed.</summary>
    ProviderFailure
}

/// <summary>
/// Represents a provider model benchmark recommendation application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public sealed class ProviderModelBenchmarkRecommendation
{
    /// <summary>Thinking effort used by the winning measured profile.</summary>
    public OllamaThinkingChoice? ThinkingEffort { get; set; }

    /// <summary>
    /// Gets or sets the profile name value that forms part of the provider model benchmark recommendation state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The profile name value exposed by <see cref="ProviderModelBenchmarkRecommendation"/>.</value>
    public string ProfileName { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the context tokens value that forms part of the provider model benchmark recommendation state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The context tokens value exposed by <see cref="ProviderModelBenchmarkRecommendation"/>.</value>
    public int ContextTokens { get; set; }
    /// <summary>
    /// Gets or sets the output tokens value that forms part of the provider model benchmark recommendation state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The output tokens value exposed by <see cref="ProviderModelBenchmarkRecommendation"/>.</value>
    public int OutputTokens { get; set; }
    /// <summary>
    /// Gets or sets the Ollama num GPU value that forms part of the provider model benchmark recommendation state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The Ollama num GPU value exposed by <see cref="ProviderModelBenchmarkRecommendation"/>.</value>
    public int? OllamaNumGpu { get; set; }
    /// <summary>
    /// Gets or sets the empirical score value that forms part of the provider model benchmark recommendation state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The empirical score value exposed by <see cref="ProviderModelBenchmarkRecommendation"/>.</value>
    public double EmpiricalScore { get; set; }
    /// <summary>
    /// Gets or sets the council score value that forms part of the provider model benchmark recommendation state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The council score value exposed by <see cref="ProviderModelBenchmarkRecommendation"/>.</value>
    public double? CouncilScore { get; set; }
    /// <summary>Numeric score from valid independent reviews only.</summary>
    public double? IndependentReviewScore { get; set; }
    /// <summary>Minimum eligibility threshold requested by the operator, when recorded.</summary>
    public int? RequiredIndependentReviewCount { get; set; }
    /// <summary>Actual review requests sent to eligible reviewers, when recorded.</summary>
    public int? AttemptedIndependentReviewCount { get; set; }
    /// <summary>Eligible reviewer responses that passed validation, when recorded.</summary>
    public int? ValidIndependentReviewCount { get; set; }
    /// <summary>Whether this recommendation may be applied under the recorded review requirement.</summary>
    public bool? IndependentReviewRequirementMet => RequiredIndependentReviewCount is int required
        ? ValidIndependentReviewCount is int valid && valid >= required
        : null;
    /// <summary>
    /// Gets or sets the rationale value that forms part of the provider model benchmark recommendation state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The rationale value exposed by <see cref="ProviderModelBenchmarkRecommendation"/>.</value>
    public string Rationale { get; set; } = string.Empty;
}

/// <summary>
/// Represents a provider model benchmark applied event application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="Model">Model value supplied to the provider model benchmark applied event operation and used when producing its result.</param>
/// <param name="Route">Route value supplied to the provider model benchmark applied event operation and used when producing its result.</param>
/// <param name="Preset">Preset value supplied to the provider model benchmark applied event operation and used when producing its result.</param>
public sealed record ProviderModelBenchmarkAppliedEvent(
    ProviderModelReference Model,
    OneWireCouncilModelRoute Route,
    CouncilModelPreset Preset);

/// <summary>
/// Represents a provider model benchmark batch applied event application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="Models">Provider model reference dependency used by the provider model benchmark batch applied event workflow to provide the corresponding application capability.</param>
/// <param name="Routes">One wire council model route dependency used by the provider model benchmark batch applied event workflow to provide the corresponding application capability.</param>
/// <param name="Preset">Preset value supplied to the provider model benchmark batch applied event operation and used when producing its result.</param>
public sealed record ProviderModelBenchmarkBatchAppliedEvent(
    IReadOnlyList<ProviderModelReference> Models,
    IReadOnlyList<OneWireCouncilModelRoute> Routes,
    CouncilModelPreset Preset);
