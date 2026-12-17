using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Security.Cryptography;
using System.Text.Json;

internal static class ContinuationFixtureFiles
{
    internal static void SaveOrCheck(this DirectContinuation index, string evidenceDirectory, string path, bool check)
    {
        if (!path.EndsWith(".continuation.json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use a new *.continuation.json file outside the evidence directory.");
        var file = new FileInfo(path);
        var source = ResolveDirectory(new DirectoryInfo(evidenceDirectory));
        if (file.Name.StartsWith("task-", StringComparison.OrdinalIgnoreCase) || file.Directory?.LinkTarget != null)
            throw new InvalidDataException("Do not use a task filename or linked directory for a snapshot.");
        for (var parent = ResolveDirectory(file.Directory!); parent != null; parent = parent.Parent)
            if (string.Equals(parent.FullName, source.FullName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Keep the recovery snapshot outside the original evidence tree.");
        if (file.LinkTarget != null) throw new InvalidDataException("Expected a regular continuation file.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(index);
        if (check)
        {
            if (!file.Exists || file.Length != bytes.Length || !File.ReadAllBytes(file.FullName).AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException("This continuation snapshot changed or is stale. Reconcile the original evidence again.");
        }
        else
        {
            using var stream = new FileStream(file.FullName, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        foreach (var group in index.Profiles.GroupBy(p => (p.EndpointOrdinal, p.Location)))
            Console.WriteLine($"Endpoint {group.Key.EndpointOrdinal} ({group.Key.Location}): " +
                $"{group.Sum(x => x.Missing.Length)} missing, {group.Sum(x => x.InFlight.Length)} in flight, " +
                $"{group.Sum(x => x.FinalOperationalFailures.Length)} completed operational failures.");
        Console.WriteLine($"Continuation snapshot {Convert.ToHexStringLower(SHA256.HashData(bytes))}. No dispatch.");
    }

    // macOS commonly supplies an absolute temporary directory beneath /var, a link to /private/var.
    private static DirectoryInfo ResolveDirectory(DirectoryInfo path)
    {
        if (path.Parent is not { } parent) return path;
        var child = new DirectoryInfo(Path.Combine(ResolveDirectory(parent).FullName, path.Name));
        return child.ResolveLinkTarget(true) as DirectoryInfo ?? child;
    }
}
