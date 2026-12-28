namespace LocalGPT.BusinessObjects;

/// <summary>Changes to the in-memory search order before confirmation.</summary>
public enum PathEdit
{
    /// <summary>Keep the current order.</summary>
    Inspect,
    /// <summary>Append a verified executable's directory.</summary>
    Append,
    /// <summary>Search one position earlier.</summary>
    Earlier,
    /// <summary>Search one position later.</summary>
    Later,
    /// <summary>Drop a single entry.</summary>
    Remove,
    /// <summary>Keep only the first occurrence of each absolute directory.</summary>
    Deduplicate
}

/// <summary>One unmodified PATH segment and the results of a local file check.</summary>
/// <param name="Directory">Original text, including any spaces.</param>
/// <param name="Absolute">Whether lookup is independent of the working directory.</param>
/// <param name="Exists">Whether the directory was found.</param>
/// <param name="Duplicate">Whether an earlier entry already searches this folder.</param>
/// <param name="Match">The requested executable, if found.</param>
public sealed record ToolchainPathRow(string Directory, bool Absolute, bool Exists, bool Duplicate, string? Match);

/// <summary>One operator's staged application PATH. Never shared between circuits.</summary>
/// <param name="Original">Snapshot used for optimistic concurrency.</param>
/// <param name="Value">Exact proposed PATH text.</param>
/// <param name="Command">Executable being resolved.</param>
/// <param name="Rows">Directories in search order.</param>
/// <param name="First">First matching executable in an absolute directory.</param>
/// <param name="CanAppend">The specified executable exists outside PATH.</param>
public sealed record ToolchainPathPreview(string Original, string Value, string Command,
    IReadOnlyList<ToolchainPathRow> Rows, string? First, bool CanAppend);

/// <summary>Fixed release metadata selected by the host, never by a supplied URL.</summary>
/// <param name="Archive">Reviewed archive name.</param>
/// <param name="Member">The only accepted binary entry.</param>
/// <param name="Digest">Pinned archive SHA-256.</param>
/// <param name="Destination">Absolute per-user executable path.</param>
/// <param name="Present">Whether the destination is already occupied.</param>
public sealed record GitHubCliPackage(string Archive, string Member, string Digest, string Destination, bool Present);
