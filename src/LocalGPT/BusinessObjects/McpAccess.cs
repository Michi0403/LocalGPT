namespace LocalGPT.BusinessObjects;

/// <summary>All inherits the available servers from the parent. Selected pins exact local pairings.</summary>
public enum McpAccessMode { All, Selected, None }

public sealed class McpServerSelection
{
    public McpAccessMode Mode { get; set; }
    public List<string> Revisions { get; set; } = [];

    // These limits follow the same participant as the MCP selection, but apply to all automatic Ollama tools.
    public int? AutomaticToolRounds { get; set; }
    public int? AutomaticToolCalls { get; set; }
    internal bool IsInherited => Mode == McpAccessMode.All && AutomaticToolRounds is null && AutomaticToolCalls is null;

    internal bool Allows(string revision) => Mode == McpAccessMode.All ||
        (Mode == McpAccessMode.Selected && Revisions?.Contains(revision, StringComparer.Ordinal) == true);

    internal McpServerSelection Intersect(McpServerSelection? other)
    {
        int? Combine(int? a, int? b) => (a, b) switch
        {
            (null, _) => b,
            (_, null) => a,
            (0, _) => b,
            (_, 0) => a,
            _ => Math.Min(a.Value, b.Value)
        };
        var mode = other is null || Mode == McpAccessMode.None || other.Mode == McpAccessMode.None
            ? McpAccessMode.None : Mode == McpAccessMode.All ? other.Mode : Mode;
        return new()
        {
            Mode = mode,
            Revisions = mode != McpAccessMode.Selected ? [] : Mode == McpAccessMode.All
                ? [.. other!.Revisions] : Revisions.Where(other!.Allows).ToList(),
            AutomaticToolRounds = Combine(AutomaticToolRounds, other?.AutomaticToolRounds),
            AutomaticToolCalls = Combine(AutomaticToolCalls, other?.AutomaticToolCalls)
        };
    }

    internal void Validate()
    {
        if (AutomaticToolRounds is < 0 || AutomaticToolCalls is < 0 || !Enum.IsDefined(Mode) || Revisions is null || Revisions.Count > 256 ||
            Revisions.Any(r => r is not { Length: 64 } || !r.All(char.IsAsciiHexDigit)))
            throw new InvalidDataException("Invalid MCP server selection.");
        Revisions = Mode == McpAccessMode.Selected ? Revisions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList() : [];
    }
}

public sealed class CouncilMcpAccess
{
    public McpServerSelection Servers { get; set; } = new();
    public Dictionary<string, McpServerSelection> Models { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal void Validate()
    {
        if (Servers is null || Models is null || Models.Count > 1024 ||
            Models.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > 2048 || pair.Value is null))
            throw new InvalidDataException("Invalid Council MCP configuration.");
        Servers.Validate();
        foreach (var selection in Models.Values) selection.Validate();
        Models = new(Models, StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>First-message settings can exist before a conversation has been saved to memory.</summary>
public sealed class ChatMcpAccess
{
    public Guid ConversationId { get; set; }
    public string TeamKey { get; set; } = "";
    public string SelectionJson { get; set; } = "{}";
}

// Only the coordinator or the local approval queue can supply this attribution.
internal sealed record McpInvocationScope(Guid? ConversationId, Guid? RunId, string TeamKey, string Role, string ModelKey);
