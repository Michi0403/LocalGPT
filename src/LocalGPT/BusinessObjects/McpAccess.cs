namespace LocalGPT.BusinessObjects;

/// <summary>All inherits the available servers from the parent. Selected pins exact local pairings.</summary>
public enum McpAccessMode { All, Selected, None }

public sealed class McpServerSelection
{
    public McpAccessMode Mode { get; set; }
    public List<string> Revisions { get; set; } = [];

    internal bool Allows(string revision) => Mode == McpAccessMode.All ||
        (Mode == McpAccessMode.Selected && Revisions?.Contains(revision, StringComparer.Ordinal) == true);

    internal McpServerSelection Intersect(McpServerSelection? other)
    {
        if (other is null || Mode == McpAccessMode.None || other.Mode == McpAccessMode.None) return new() { Mode = McpAccessMode.None };
        if (Mode == McpAccessMode.All) return other;
        if (other.Mode == McpAccessMode.All) return this;
        return new() { Mode = McpAccessMode.Selected, Revisions = Revisions.Where(other.Allows).ToList() };
    }

    internal void Validate()
    {
        if (!Enum.IsDefined(Mode) || Revisions is null || Revisions.Count > 256 ||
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
