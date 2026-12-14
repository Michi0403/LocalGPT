namespace LocalGPT.BusinessObjects;

/// <summary>Append-only training, trial, inference, and activation records in the application profile.</summary>
public sealed class NutsNeuralRecord
{
    public long Sequence { get; set; }
    public string Key { get; set; } = "";
    public string Scope { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Payload { get; set; } = "";
}

public sealed record NutsPolicyScope(string TeamKey, string Role, Guid? ProjectId, Guid? ProjectRevisionId,
    string Evaluator, string EvaluatorRevision);
public sealed record NutsRouteRevision(string RouteKey, string ModelRevision);

/// <summary>The human identifies equivalent task wordings by family. Objective targets and hashes come from the receiver.</summary>
public sealed record NutsDatasetSelection(string EvidenceId, string Family, bool Validation);
public sealed record NutsTrainingExample(string EvidenceId, Guid RunId, string Family, bool Validation,
    NutsRouteRevision Route, string PromptSha256, string SourceSha256, bool Passed, string EvidenceKind)
{
    // Omit the field for pre-existing policies so their saved revision hashes remain valid.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? WorkbookMovementsSha256 { get; init; }

    /// <summary>Observed provider input for a structured response that received approved project knowledge.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? ReferenceInputSha256 { get; init; }
}
public sealed record NutsTrainingRecipe(int HiddenUnits, int Epochs, double LearningRate, int Seed);
public sealed record NutsRankerWeights(double[][] Input, double[] HiddenBias, double[] Output, double OutputBias);
public sealed record NutsTrainedPolicy(int SchemaVersion, NutsPolicyScope Scope, string DatasetSha256,
    NutsTrainingRecipe Recipe, IReadOnlyList<NutsTrainingExample> Examples, IReadOnlyList<NutsRouteRevision> Routes,
    NutsRankerWeights Weights, double ValidationLogLoss)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? SourceSelection { get; init; }
}

/// <summary>Expected functional result fixed by the reviewer before the Council receives the task.</summary>
public sealed record NutsFunctionalFamily(string Id, string PromptSha256, bool NegativeControl, string ExpectedOutputSha256);
public sealed record NutsGuestTrainingFamily(string Id, string PromptSha256, bool Validation, string ExpectedOutputSha256);
public sealed record NutsGuestTrainingSpecification(string ConditionsSha256, string SandboxProviderId, string LanguageKey,
    string Runtime, IReadOnlyList<NutsGuestTrainingFamily> Families)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? SourceSelection { get; init; }
}
public sealed record NutsTrialSpecification(string ConditionsSha256, double MinimumGain, int Repetitions,
    string SandboxProviderId, string LanguageKey, string Runtime, IReadOnlyList<NutsFunctionalFamily> Families)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? Comparison { get; init; }

    /// <summary>Wall time from role selection through the last approved guest, including operator review.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int? StrategyMaxMilliseconds { get; init; }

    /// <summary>Maximum assignments per file including all configured source recovery passes in a version 3 trial.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int? StrategyAuthorAssignments { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? SourceSelection { get; init; }
}
internal sealed record NutsPolicyTrial(NutsTransferManifest Manifest, NutsTrialSpecification Specification)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? StrategyPlanSha256 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public long PlannedRuns => (StrategyPlanSha256 == null ? 2L : 3L) * Manifest.Families.Count * Manifest.Repetitions;
}
internal sealed record NutsPolicyDecision(string Policy, string Previous, Guid TrialId, string ConditionsSha256, string Action)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? EvidenceSha256 { get; init; }
}
internal sealed record NutsPolicySelection(Guid RunId, DateTimeOffset StartedUtc, string ConditionsSha256, string PromptSha256,
    string Revision, IReadOnlyList<NutsRouteRevision> Selected, IReadOnlyList<string> Baseline,
    IReadOnlyDictionary<string, double> Scores, Guid? TrialId, string? Family, int Repetition, bool Candidate,
    IReadOnlyList<NutsRouteRevision> Eligible, string Reason)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public Guid? TrainingPlanId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public string? StrategyArm { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? GuestExperimentId => TrialId ?? TrainingPlanId;
}
internal sealed record NutsDraftProjectBinding(Guid CouncilRunId,
    [property: System.Text.Json.Serialization.JsonPropertyName("TrialId")] Guid ExperimentId, Guid? OriginProjectId,
    Guid? OriginRevisionId, Guid OutputProjectId, Guid OutputRevisionId);
internal sealed record NutsTerminalSource(Guid ReviewId, Guid ProjectId, Guid ProjectRevisionId, string RelativePath,
    Guid AssignmentId, string SourceReceiptId, string SourceSha256, bool ArchivedForRepair, DateTimeOffset SealedUtc);
internal sealed record NutsPlanningInput(Guid CouncilRunId, Guid TrialId, string InputSha256, string OtherRolesSha256)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int? AuthorAssignments { get; init; }
}
internal sealed record NutsExhaustedDraft(string BindingSha256, string ReviewSha256, string AttemptsSha256,
    int Assignments, int AuthorAttempts);
internal sealed record NutsCouncilTerminal(Guid Id, Guid CouncilRunId, Guid TrialId, string PlanSha256,
    string SelectionSha256, string PlanningSha256, DateTimeOffset CompletedUtc, SourcePlanningFailure Failure, int Attempts)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public NutsExhaustedDraft? Draft { get; init; }
}
internal sealed record NutsGuestLaunch(Guid? ProjectId, string ProviderId, string LanguageKey, string Runtime,
    DateTimeOffset StartedUtc, string? CheckedContractSha256);
internal sealed record NutsSandboxBinding(Guid GuestRunId, Guid CouncilRunId,
    [property: System.Text.Json.Serialization.JsonPropertyName("TrialId")] Guid ExperimentId, string SourceReceiptId,
    string SourceSha256, string ExpectedOutputSha256, string InputConditionsSha256, NutsDraftProjectBinding? DraftProject = null)
{
    public NutsGuestLaunch? Launch { get; init; }
    public string? ProvenanceSha256 { get; init; }
}
internal sealed record NutsSandboxObservation(NutsSandboxBinding Binding, string? ObservedOutputSha256,
    string EvaluatorRevision, string Status, int? ExitCode, bool? Passed)
{
    public SessionSandboxRuntimeIdentity? RuntimeIdentity { get; init; }
    public SessionSandboxOutcomeKind? Outcome { get; init; }
    public string? OutcomeEvaluatorRevision { get; init; }
    public DateTimeOffset? CompletedUtc { get; init; }
}
internal sealed record NutsGuestTrainingPlan(Guid Id, NutsPolicyScope Scope, DateTimeOffset RegisteredUtc,
    NutsGuestTrainingSpecification Specification);
internal sealed record NutsApprovedPolicyCommand(string Action, NutsPolicyScope? Scope = null,
    NutsTrainingRecipe? Recipe = null, IReadOnlyList<NutsDatasetSelection>? Dataset = null,
    string? Policy = null, NutsTrialSpecification? Trial = null, Guid? TrialId = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public NutsGuestTrainingSpecification? GuestTraining { get; init; }
}
