namespace LocalGPT.BusinessObjects;

/// <summary>A requested output, never a permission to create or share it.</summary>
public sealed class ChatOutputRequirement
{
    /// <summary>Document kind, media class or local package type.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>One stable review identity, recorded before crossing the approval boundary.</summary>
    public Guid OperationId { get; set; }
    /// <summary>Exact dispatch for a tool request made by a Council participant.</summary>
    public DeferredDeliveryDispatch? Dispatch { get; set; }
    /// <summary>Exact peer selected for this order.</summary>
    public string PeerId { get; set; } = string.Empty;
    /// <summary>Originating attempt, including any repair wave.</summary>
    public Guid RunId { get; set; }
    /// <summary>Only a validated local route may be recorded here.</summary>
    public string DownloadUrl { get; set; } = string.Empty;
    /// <summary>Current state suitable for the user and a subsequent repair round.</summary>
    public string Status { get; set; } = string.Empty;
}

/// <summary>One main publication reported by the selected peer, scoped to a chat query.</summary>
/// <param name="Id">Current browser circuit.</param>
/// <param name="PublicationId">Stable publication identity.</param>
/// <param name="Title">Display label only.</param>
/// <param name="CurrentPage">One-based page number.</param>
/// <param name="CurrentPageId">Stable page identity if the receiver supports it.</param>
public sealed record ChatEditorTarget(Guid Id, Guid PublicationId, string Title, int CurrentPage, Guid? CurrentPageId)
{
    /// <summary>Distinguishes identical titles opened in several tabs.</summary>
    public string Label => $"{Title} · page {CurrentPage} · tab {Id.ToString("N")[..8]}";
    /// <summary>Placement evidence supplied by the existing read-only 1-Wire inspection.</summary>
    public List<ChatEditorObject>? Objects { get; init; }
}

/// <summary>IDs reported by the receiving publication.</summary>
/// <param name="Id">Inserted object identity.</param>
/// <param name="PageId">Owning page.</param>
/// <param name="Page">Page position for legacy receivers.</param>
public sealed record ChatEditorObject(Guid Id, Guid PageId, int Page);
