using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>A user-authored role assessment across provider-qualified models.</summary>
public sealed class NutsBenchmarkScenario
{
    /// <summary>Stable scenario identity for an explicitly versioned definition. Legacy definitions may omit it.</summary>
    public Guid? ScenarioId { get; init; }

    /// <summary>Positive revision of the identified scenario.</summary>
    public int? Revision { get; init; }

    /// <summary>The scenario name retained with its benchmark report.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Operator attestation that these cases were excluded from training and tuning.</summary>
    public bool HeldOut { get; init; }

    /// <summary>Ordered cases used for every selected model and profile.</summary>
    public List<NutsBenchmarkCase> Cases { get; init; } = [];

    /// <summary>Verified UTF-8 reference files shared with every case and its reviewers.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<NutsScenarioAttachment>? Attachments { get; set; }
}

/// <summary>A portable reference file. A ZIP manifest can supply its text in a sibling entry.</summary>
/// <param name="Path">Exact relative path in the portable package.</param>
/// <param name="Sha256">SHA-256 of the UTF-8 bytes, including any byte order mark.</param>
/// <param name="Text">Verified content retained with the frozen scenario and its JSON export.</param>
public sealed record NutsScenarioAttachment(string Path, string Sha256, string? Text = null);

/// <summary>Identity of the scenario definition frozen before a benchmark dispatches any provider calls.</summary>
public sealed record NutsBenchmarkScenarioIdentity(Guid? ScenarioId, int? Revision, string Sha256);

/// <summary>Lineage of a harder practice exercise. Original definitions have implicit level one.</summary>
public sealed record NutsCaseDifficulty(int Level, string OriginalName, string ParentSha256);

internal sealed record NutsDifficultyRow(string Case, int Level, int FirstPasses, int? Batch, string? Notice);
internal sealed record NutsDifficultyPlan(List<NutsDifficultyRow> Rows, List<NutsBenchmarkScenario> Batches, string? Notice);

/// <summary>One role exercise with an independently supplied answer key.</summary>
public sealed class NutsBenchmarkCase
{
    /// <summary>Absent on baseline cases so their frozen identities remain unchanged.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NutsCaseDifficulty? Difficulty { get; init; }

    /// <summary>Reviewed family shared by equivalent exercises in this team and role. Required for reviewer calibration.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Family { get; init; }

    /// <summary>A unique label within this scenario.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The configured Council team key.</summary>
    public string TeamKey { get; init; } = string.Empty;

    /// <summary>The configured role name within the team.</summary>
    public string Role { get; init; } = string.Empty;

    /// <summary>The exercise and requested JSON response shape.</summary>
    public string Prompt { get; init; } = string.Empty;

    /// <summary>Expected JSON properties and values, kept out of the exercise prompt.</summary>
    public Dictionary<string, JsonElement> Expected { get; init; } = [];
}

/// <summary>Frozen identity of a reviewer calibration exercise. Names, ordering and answer-key edits do not change prompt identity.</summary>
public sealed record NutsCalibrationCase(string Team, string Role, string? Family, string PromptSha256);

/// <summary>Observed case results for one model, profile and team role.</summary>
public sealed record NutsRoleEvidence(
    string ModelSelectionKey,
    string ModelDisplayName,
    string ProfileName,
    string TeamKey,
    string Role,
    int Passed,
    IReadOnlyList<string> CapabilityGaps,
    IReadOnlyList<string> UnmeasuredCases)
{
    /// <summary>Measured context limit. Older reports may omit it.</summary>
    public int? ContextTokens { get; init; }

    /// <summary>Measured output limit. Older reports may omit it.</summary>
    public int? OutputTokens { get; init; }

    /// <summary>Ollama GPU layer setting when the measured profile overrides it.</summary>
    public int? OllamaNumGpu { get; init; }

    /// <summary>Total elapsed time for all passed cases in this role and profile.</summary>
    public long? PassedCaseMilliseconds { get; init; }

    /// <summary>Subset of capability gaps with unusable JSON. Null when the report predates this distinction.</summary>
    public IReadOnlyList<string>? InvalidFormatCases { get; init; }

    /// <summary>Subset of capability gaps where a JSON object was scored and failed its content check.</summary>
    public IReadOnlyList<string>? WrongContentCases { get; init; }

    /// <summary>A same-run alternative to retest on fresh cases. This never changes the assigned route.</summary>
    public NutsFormatRecovery? FormatRecovery { get; init; }
}

/// <summary>Matched malformed cases solved under another budget without losing an existing success.</summary>
public sealed record NutsFormatRecovery(string ProfileName, int ContextTokens, int OutputTokens, int RecoveredCases);
