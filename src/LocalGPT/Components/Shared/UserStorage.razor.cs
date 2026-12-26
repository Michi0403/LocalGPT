using LocalGPT.BusinessObjects;

namespace LocalGPT.Components.Shared;

/// <summary>Local storage inventory. Leaving the view cancels any in-flight scan or text preview.</summary>
public partial class UserStorage : IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private IReadOnlyList<StorageLocation> locations = [];
    private IReadOnlyList<StorageEntry> rows = [];
    private StorageLocation? root;
    private StorageListing? listing;
    private StorageEntry? selected;
    private string? preview;
    private string message = string.Empty;
    private string name = string.Empty;
    private bool creating;
    private bool logsOnly;
    private bool busy;
    private bool tree;
    private long visibleBytes;
    private (string Kind, int Count, long Size)[] categories = [];
    private bool exploring;
    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            if (!Storage.IsDesktop)
            {
                message = Label("Open Storage on the computer running LocalGPT.");
                return;
            }
            locations = Storage.Locations();
            if (locations.Count > 0) await LoadAsync(locations[0], locations[0].Path, false);
            else message = Label("No storage location is available.");
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            Logger.LogDebug("Storage closed during initialization.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Storage initialization failed ({FailureType}).", ex.GetType().Name);
            message = Label("Storage locations could not be loaded.");
            Notifier.ShowWarning("LoginDisplayToasts", message, Label("Storage"));
        }
    }

    /// <summary>Translates storage labels with the host's UI language.</summary>
    /// <param name="text">Default label.</param>
    /// <returns>Localized text when available.</returns>
    private string Label(string text)
    {
        try
        {
            return Localization.Get("Storage." + text, fallback: text);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Storage label unavailable ({FailureType}).", ex.GetType().Name);
            return text;
        }
    }

    /// <summary>Formats the summary using binary units. The grid retains exact sortable bytes.</summary>
    /// <param name="bytes">Size of the listed files.</param>
    /// <returns>Localized quantity with its unit.</returns>
    private string FormatSize(long bytes)
    {
        try
        {
            return bytes switch
            {
                >= 1L << 40 => $"{bytes / (double)(1L << 40):N1} TiB",
                >= 1L << 30 => $"{bytes / (double)(1L << 30):N1} GiB",
                >= 1L << 20 => $"{bytes / (double)(1L << 20):N1} MiB",
                >= 1024 => $"{bytes / 1024d:N1} KiB",
                _ => $"{bytes:N0} {Label("Bytes")}"
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Storage size formatting failed ({FailureType}).", ex.GetType().Name);
            return bytes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Commits navigation only after a successful scan, keeping the previous path on failure.</summary>
    /// <param name="location">Chosen location.</param>
    /// <param name="path">Path within the location.</param>
    /// <param name="recursive">Whether to include the full subtree.</param>
    private async Task LoadAsync(StorageLocation location, string path, bool recursive)
    {
        if (busy) return;
        try
        {
            busy = true;
            message = string.Empty;
            var result = await Storage.BrowseAsync(location, path, recursive, lifetime.Token);
            categories = result.Entries.Where(row => row.Bytes.HasValue)
                .GroupBy(row => row.Kind, StringComparer.Ordinal)
                .Select(group => (Kind: group.Key, Count: group.Count(), Size: group.Sum(row => row.Bytes ?? 0)))
                .Where(group => group.Size > 0)
                .OrderByDescending(group => group.Size).ThenBy(group => group.Kind, StringComparer.Ordinal)
                .Take(4).ToArray();
            listing = result;
            root = location;
            rows = result.Entries;
            visibleBytes = result.Size;
            tree = recursive;
            logsOnly = false;
            selected = null;
            preview = null;
            CancelFolder();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            Logger.LogDebug("Storage scan canceled on close.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Storage navigation failed ({FailureType}).", ex.GetType().Name);
            message = Label("Cannot read this location. Check permissions or choose another folder.");
            Notifier.ShowWarning("LoginDisplayToasts", message, Label("Storage"));
        }
        finally { busy = false; }
    }

    /// <summary>Opens directories or shows details for an entry in the current inventory.</summary>
    /// <param name="entry">Selected grid row.</param>
    private async Task InspectAsync(StorageEntry entry)
    {
        if (root == null || busy || !rows.Contains(entry)) return;
        try
        {
            if (entry.Bytes == null)
            {
                await LoadAsync(root, entry.Path, false);
                return;
            }
            busy = true;
            message = string.Empty;
            selected = entry;
            preview = null;
            if (root.Content && System.IO.Path.GetExtension(entry.Name).ToLowerInvariant() is ".txt" or ".csv" or ".md")
                preview = await Storage.PreviewAsync(root, entry, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            Logger.LogDebug("Preview canceled on close.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Storage selection failed ({FailureType}).", ex.GetType().Name);
            message = Label("Preview unavailable. Refresh to check whether the file moved.");
            Notifier.ShowWarning("LoginDisplayToasts", message, Label("Storage"));
        }
        finally { busy = false; }
    }

    /// <summary>Filters the current inventory without opening log contents.</summary>
    private void ToggleLogs()
    {
        try
        {
            if (listing == null || busy) return;
            logsOnly = !logsOnly;
            rows = logsOnly ? listing.Entries.Where(item => item.Kind == "Log").ToArray() : listing.Entries;
            visibleBytes = logsOnly ? rows.Sum(row => row.Bytes ?? 0) : listing.Size;
            selected = null;
            preview = null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError("Storage filter failed ({FailureType}).", ex.GetType().Name);
            message = Label("Could not filter this list.");
            Notifier.ShowWarning("LoginDisplayToasts", message, Label("Storage"));
        }
    }

    /// <summary>Starts a fresh folder name without writing to disk.</summary>
    private void BeginFolder()
    {
        try
        {
            creating = true;
            name = string.Empty;
            message = string.Empty;
        }
        catch (Exception ex)
        {
            Logger.LogError("Folder editor failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Clears the draft name on cancel or directory change.</summary>
    private void CancelFolder()
    {
        try
        {
            creating = false;
            name = string.Empty;
        }
        catch (Exception ex)
        {
            Logger.LogError("Folder editor reset failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Creates only the confirmed child and opens it after success.</summary>
    private async Task CreateAsync()
    {
        try
        {
            if (!creating || busy || root?.Content != true || listing == null) return;
            var path = Storage.CreateFolder(listing.Folder, name);
            CancelFolder();
            await LoadAsync(root, path, false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Folder creation failed ({FailureType}).", ex.GetType().Name);
            message = Label(ex switch
            {
                ArgumentException => "Enter one valid folder name without a path.",
                UnauthorizedAccessException => "This folder does not allow changes.",
                _ => "Could not create the folder. Check for an existing name, permissions or a full disk."
            });
            Notifier.ShowWarning("LoginDisplayToasts", message, Label("Storage"));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            lifetime.Cancel();
            lifetime.Dispose();
        }
        catch (Exception ex)
        {
            Logger.LogError("Storage cleanup failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }
}
