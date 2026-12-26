namespace LocalGPT.BusinessObjects;

/// <summary>A named location resolved by the application, never supplied by a remote client.</summary>
/// <param name="Title">Short label for the location picker.</param>
/// <param name="Path">Absolute path in the current user's layout.</param>
/// <param name="Content">Allows previews of supported user content and creation of child folders.</param>
public sealed record StorageLocation(string Title, string Path, bool Content = false);

/// <summary>One non-link item in a local storage listing. Paths stay in the local circuit.</summary>
/// <param name="Name">Name relative to the selected folder.</param>
/// <param name="Path">Path of the enumerated entry.</param>
/// <param name="Kind">File category or folder label.</param>
/// <param name="Bytes">File size, or null for a directory.</param>
/// <param name="Changed">Last modification time in host local time.</param>
public sealed record StorageEntry(string Name, string Path, string Kind, long? Bytes, DateTime Changed);

/// <summary>Bounded inventory of a single folder or tree. Partial totals are marked in the view.</summary>
/// <param name="Folder">Directory currently being inspected.</param>
/// <param name="Parent">Parent within the current root, if any.</param>
/// <param name="Entries">Directories first, then files, each group ordered by name.</param>
/// <param name="Size">Total bytes of listed files.</param>
/// <param name="Partial">A limit or inaccessible entry prevented a complete listing.</param>
public sealed record StorageListing(string Folder, string? Parent, IReadOnlyList<StorageEntry> Entries, long Size, bool Partial);
