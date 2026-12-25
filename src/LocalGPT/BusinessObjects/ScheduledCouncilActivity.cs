namespace LocalGPT.BusinessObjects;

public enum ScheduledActivityKind { Council, SoloChat, Benchmark, Training, IdentityDataset, Api, Organic, BenchmarkReport, FolderReport, KnowledgeSync, PublisherReport }
public enum ScheduledChatContext { Fresh, Selected, Series }
public enum ActivityRepeat { Once, Hourly, Daily, Weekdays, Weekly, Monthly }
public enum ActivityPhase { Planned, Running, Completed, Review, Failed, Cancelled, Interrupted, Missed, Waiting, Warning }

/// <summary>One independent occurrence. History remains bound to the exact request that ran.</summary>
public sealed class ScheduledCouncilActivity
{
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public int Position { get; set; }
    public string Title { get; set; } = "";
    public string PlanJson { get; set; } = "";
    public DateTime DueUtc { get; set; }
    public DateTime? StartedUtc { get; set; }
    public DateTime? EndedUtc { get; set; }
    public DateTime? ReadUtc { get; set; }
    public ActivityPhase Phase { get; set; }
    public string ResultJson { get; set; } = "";
    public Guid Version { get; set; }
}

/// <summary>Report source attached to one team or conversation, independent of tool grants.</summary>
public sealed class ScheduledReportSource
{
    public string Scope { get; set; } = "";
    public string Folder { get; set; } = "";
}

public sealed record ScheduledModel(string Key, string Name, string Revision);

/// <summary>Time is a wall-clock appointment in the time zone chosen by the local operator.</summary>
public sealed record CouncilActivityPlan
{
    public string Title { get; set; } = "";
    public ScheduledActivityKind Kind { get; set; }
    public string Prompt { get; set; } = "";
    public string RequiredResponse { get; set; } = "";
    /// <summary>Keep text-only solo requests within their original permissions when the scheduler runs them later.</summary>
    public bool DisableAutomaticTools { get; set; }
    public DateTime Start { get; set; }
    public string Zone { get; set; } = TimeZoneInfo.Local.Id;
    public ActivityRepeat Repeat { get; set; }
    public int Interval { get; set; } = 1;
    public int AnchorPosition { get; set; }
    public DateTime? Until { get; set; }
    public int DurationMinutes { get; set; } = 30;
    public string TeamKey { get; set; } = "general";
    public List<ScheduledModel> Models { get; set; } = [];
    public Guid? SettingsSource { get; set; }
    public ScheduledChatContext Context { get; set; }
    public Guid? ConversationId { get; set; }
    /// <summary>Originating browser scope for matching scheduled results without trusting incoming activity IDs.</summary>
    public Guid? CompanionOwner { get; set; }
    /// <summary>Pin newly produced files for a device that has been granted result downloads.</summary>
    public bool PinCompanionOutputs { get; set; }
    /// <summary>Check for a returned file without forcing an implementation archive.</summary>
    public bool RequireOutput { get; set; }
    /// <summary>Allow goal planning to route the occurrence among enabled teams instead of pinning one preset.</summary>
    public bool AutoCouncil { get; set; }
    /// <summary>Optional document type requested through the companion's format picker.</summary>
    public string OutputFormat { get; set; } = "";
    public bool GenerateArtifacts { get; set; }
    public int MaxContextTokens { get; set; } = 4096;
    public int MaxOutputTokens { get; set; } = 1024;
    public int ModelTimeoutSeconds { get; set; } = 180;
    public int? GpuLayers { get; set; }
    public bool ParallelRoads { get; set; }
    public int ResourceLoadPercent { get; set; } = 30;
    public int MaxParallelModels { get; set; } = 1;
    public List<LocalGPT.WireProtocol.OneWireCouncilModelRoute> Routes { get; set; } = [];
    public McpServerSelection Servers { get; set; } = new() { Mode = McpAccessMode.None };
    public int Rounds { get; set; } = 1;
    public int Tasks { get; set; } = 3;
    public int Profiles { get; set; } = 1;
    public bool CouncilReview { get; set; }
    public bool IncludeMemory { get; set; }
    public Guid? AfterSeries { get; set; }
    public string InputFolder { get; set; } = "";
    public string OutputFolder { get; set; } = "";
    public bool Excel { get; set; } = true;
    public bool Website { get; set; }
    public bool Chart { get; set; }
    public int ReportRuns { get; set; } = 20;
    public string Repository { get; set; } = "";
    public string Branch { get; set; } = "main";
    public string FileFilter { get; set; } = @"\.md$";
    public string RoleTags { get; set; } = "";
    public string Topics { get; set; } = "";
    public int FileCount { get; set; } = 20;
    public Guid? TriggerId { get; set; }
    public string TrainingJob { get; set; } = "";
    public string CheckpointId { get; set; } = "";
    public string CheckpointRevision { get; set; } = "";
    public string Function { get; set; } = "";
    public string SchemaHash { get; set; } = "";
    public string Arguments { get; set; } = "{}";
    public string PeerId { get; set; } = "";
    public string CapabilityKey { get; set; } = "";
}

public sealed record ScheduledFile(string Name, string Url, string? Digest = null)
{
    /// <summary>SHA-256 of a managed artifact at delivery. Separate from a report's path verification.</summary>
    public string? CompanionDigest { get; init; }
}
public sealed record ScheduledOutcome(string Summary, Guid? Conversation = null,
    Guid? Run = null, List<ScheduledFile>? Files = null, bool NeedsReview = false, bool Failed = false,
    string? ReviewHash = null, string? Revision = null, List<Guid>? Operations = null, string? Warning = null, string? ApprovalNote = null,
    ScheduledBrowserCheck? BrowserCheck = null, string? BrowserAdviceReceipt = null);
public sealed record ScheduledBrowserCheck(Guid RequestId, Guid? TabId);
public sealed record ActivityEntry(ScheduledCouncilActivity Item, CouncilActivityPlan Plan, ScheduledOutcome? Result)
{
    // A provider or benchmark run ID is not a Council archive.
    public Guid? CouncilSessionId => Plan.Kind == ScheduledActivityKind.Council ||
        (Plan.CouncilReview && Result?.Conversation != null) ? Result?.Run : null;

    public bool Error => Item.Phase is ActivityPhase.Interrupted or ActivityPhase.Missed or ActivityPhase.Failed;
    public bool Caution => !Error && (Item.Phase is ActivityPhase.Warning or ActivityPhase.Review || Result?.Warning != null);
    public string PhaseLabel => Item.Phase switch
    {
        ActivityPhase.Interrupted => "Outcome unknown",
        ActivityPhase.Warning when Result?.BrowserCheck != null => "Check browser result",
        ActivityPhase.Warning => "Check answer",
        ActivityPhase.Review => "Review needed",
        _ => Item.Phase.ToString()
    };
}
public sealed record ScheduledEndpoint(string PeerId, string Peer, string Capability, string Label, string SchemaHash,
    string Description, string Schema);
