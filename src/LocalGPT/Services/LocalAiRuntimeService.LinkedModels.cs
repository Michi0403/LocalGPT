using LocalGPT.BusinessObjects;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>Resolves model files linked from an existing library.</summary>
public sealed partial class LocalAiRuntimeService
{
    // Only the owner's library can nominate external snapshots. Never discover or execute
    // manifests, plugins or Python environments from a removable volume.
    private sealed record LinkedSnapshot(LocalAiModelInstallation Model, Dictionary<string,long> Files);

    private void AddLinkedModels(string root, List<LocalAiModelInstallation> result)
    {
        try
        {
            var index = new FileInfo(Path.Combine(root, ".localgpt", "linked-models.json"));
            if (!index.Exists || index.LinkTarget != null || index.Length > 1048576) return;
            var links = JsonSerializer.Deserialize<LinkedSnapshot[]>(File.ReadAllText(index.FullName), JsonOptions);
            foreach (var link in links ?? [])
            {
                if (link?.Model is not { TrustRemoteCode: false, Adapter: "diffusers" or "transformers" } model ||
                    link.Files is not { Count: > 0 } || string.IsNullOrWhiteSpace(model.ModelId) ||
                    model.Revision is not { Length: 40 } || !model.Revision.All(Uri.IsHexDigit) ||
                    model.InstallationId != BuildInstallationId(model.ModelId, model.Revision) ||
                    result.Any(m => m.InstallationId.Equals(model.InstallationId, StringComparison.OrdinalIgnoreCase)) ||
                    string.IsNullOrWhiteSpace(model.LocalPath) || !Path.IsPathFullyQualified(model.LocalPath) ||
                    platform.IsSameOrDescendantPath(root, model.LocalPath) || !CheckLinkedFiles(link)) continue;
                model.IsExternal = true;
                result.Add(model);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning("Linked model inventory unavailable ({Reason}). Managed models remain available.", ex.GetType().Name);
        }
    }

    private bool CheckLinkedFiles(LinkedSnapshot link)
    {
        try
        {
            var directory = new DirectoryInfo(link.Model.LocalPath);
            if (!directory.Exists || directory.Parent is null) return false;
            for (var parent = directory; parent is not null; parent = parent.Parent)
                if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            var folders = new Stack<DirectoryInfo>();
            folders.Push(directory);
            int files = 0;
            while (folders.TryPop(out var folder))
            {
                foreach (var entry in folder.EnumerateFileSystemInfos())
                {
                    if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
                    if (entry is DirectoryInfo sub)
                    {
                        folders.Push(sub);
                        continue;
                    }
                    var key = Path.GetRelativePath(directory.FullName, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');
                    if (entry is not FileInfo file || file.Extension is not (".safetensors" or ".json" or ".txt" or ".model") ||
                        !link.Files.TryGetValue(key, out var length) || file.Length != length) return false;
                    files++;
                }
            }
            return files == link.Files.Count && link.Files.Keys.Any(k => k.EndsWith(".safetensors", StringComparison.Ordinal));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            logger.LogWarning("Skipped a disconnected or unreadable linked model ({Reason}).", ex.GetType().Name);
            return false;
        }
    }
}
