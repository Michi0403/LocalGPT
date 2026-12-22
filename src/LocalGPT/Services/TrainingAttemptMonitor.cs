using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Restores packaged training history and records lost scheduler ownership on application startup.</summary>
public sealed class TrainingAttemptMonitor(ILocalGptApplicationPathService paths, ILocalGptRuntimePolicyDataService policy,
    IPlatformRuntimeService platform, ILogger<TrainingAttemptMonitor> logger)
{
    /// <summary>Marks an active receipt interrupted only after acquiring its original owner's lease.</summary>
    public void Reconcile(CancellationToken cancellationToken)
    {
        try
        {
            Scan(reconcile: true, maximum: 0, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("TrainingAttemptMonitor.Reconcile failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Projects existing attempt receipts for the monitor without modifying them or launching work.</summary>
    internal IReadOnlyList<PythonJobSnapshot> ReadJobs(int maximum)
    {
        try
        {
            return Scan(reconcile: false, maximum, CancellationToken.None);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("TrainingAttemptMonitor.ReadJobs failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private PythonJobSnapshot[] Scan(bool reconcile, int maximum, CancellationToken cancellationToken)
    {
        var result = new SortedSet<PythonJobSnapshot>(Comparer<PythonJobSnapshot>.Create((left, right) =>
        {
            var order = right.CreatedAtUtc.CompareTo(left.CreatedAtUtc);
            return order != 0 ? order : left.JobId.CompareTo(right.JobId);
        }));
        try
        {
            var userRoot = Path.GetFullPath(paths.GetLayout().UserDataRoot);
            var root = Path.GetFullPath(Path.Combine(userRoot, policy.GetString("ModelTrainingRootFolderName")));
            if (platform.PathsEqual(userRoot, root) || !platform.IsSameOrDescendantPath(userRoot, root) || !Directory.Exists(root))
                return [];
            for (var current = new DirectoryInfo(root); current != null && !platform.PathsEqual(current.FullName, userRoot); current = current.Parent)
                if (current.Attributes.HasFlag(FileAttributes.ReparsePoint)) return [];

            var directories = new Stack<string>();
            directories.Push(root);
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
            while (directories.TryPop(out var folder))
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var child in Children(folder, options))
                {
                    if (Path.GetFileName(child) != "attempts")
                    {
                        directories.Push(child);
                        continue;
                    }
                    foreach (var attempt in Children(child, options))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!Guid.TryParseExact(Path.GetFileName(attempt), "N", out var id)) continue;
                        var snapshot = ReadAttempt(attempt, id, reconcile);
                        if (reconcile || snapshot == null) continue;
                        result.Add(snapshot);
                        if (result.Count > maximum) result.Remove(result.Max!);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            logger.LogWarning("Training history could not be fully enumerated ({ErrorType}).", ex.GetType().Name);
        }
        return result.ToArray();
    }

    // Enumerate each folder separately so other jobs can still be recovered if this one disappears.
    private string[] Children(string folder, EnumerationOptions options)
    {
        try { return Directory.GetDirectories(folder, "*", options); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug("Training history folder unavailable ({ErrorType}).", ex.GetType().Name);
            return [];
        }
    }

    private PythonJobSnapshot? ReadAttempt(string folder, Guid attemptId, bool reconcile)
    {
        try
        {
            var path = Path.Combine(folder, "attempt.json");
            var receipt = ReadReceipt(path, attemptId);
            if (receipt?["status"]?.GetValue<string>() is "queued" or "running")
                receipt = CheckOwner(path, attemptId, receipt, reconcile);
            if (receipt == null) return null;
            var status = receipt["status"]?.GetValue<string>();
            var label = status switch
            {
                "queued" => "Queued", "running" => "Running", "failed" => "Failed", "completed" => "Completed",
                "cancelled" => "Cancelled", "interrupted" => "Interrupted", "unverified" => "Owner unverified",
                "unavailable" => "Owner unavailable", _ => null
            };
            if (label == null) return null;
            return new PythonJobSnapshot
            {
                JobId = attemptId, Operation = "model-training.lora", Lane = "unassigned-device", Status = label,
                CreatedAtUtc = receipt["submittedAtUtc"]!.GetValue<DateTime>(), StartedAtUtc = receipt["startedAtUtc"]?.GetValue<DateTime>(),
                CompletedAtUtc = status is "failed" or "completed" or "cancelled" or "interrupted" ? receipt["updatedAtUtc"]!.GetValue<DateTime>() : null,
                Succeeded = status == "completed",
                TrainingProgress = status == "interrupted" ? new PythonTrainingProgress("Training owner interrupted", null, null) : null
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            logger.LogDebug("Training attempt {AttemptId} could not be read ({ErrorType}).", attemptId, ex.GetType().Name);
            return null;
        }
    }

    private JsonObject? CheckOwner(string path, Guid attemptId, JsonObject receipt, bool reconcile)
    {
        try
        {
            var folder = Path.GetDirectoryName(path)!;
            if (!Guid.TryParse(receipt["ownerId"]?.ToString(), out var ownerId) || ownerId == Guid.Empty)
            {
                receipt["status"] = "unverified";
                return receipt;
            }
            var lease = Path.Combine(folder, $"owner-{ownerId:N}.lock");
            FileStream ownership;
            try
            {
                if (!File.Exists(lease) || File.GetAttributes(lease).HasFlag(FileAttributes.ReparsePoint))
                {
                    receipt["status"] = "unverified";
                    return receipt;
                }
                ownership = new FileStream(lease, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when (platform.ToolchainPlatform == ToolchainPlatformKind.Windows
                ? (ex.HResult & 0xffff) is 32 or 33
                : (ex.HResult & 0xffff) is 11 or 35)
            {
                return receipt; // Another process holds this attempt's exclusive lease.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                receipt["status"] = "unverified";
                return receipt;
            }
            using (ownership)
            {
                // The previous owner may have completed between our initial read and lease acquisition.
                var current = ReadReceipt(path, attemptId);
                if (current == null || !Guid.TryParse(current["ownerId"]?.ToString(), out var currentOwner) || currentOwner != ownerId)
                    return null;
                var status = current["status"]?.GetValue<string>();
                if (status is not ("queued" or "running")) return current;
                if (!reconcile)
                {
                    current["status"] = "unavailable";
                    return current;
                }
                current["lastOwnedStatus"] = status;
                current["status"] = "interrupted";
                current["updatedAtUtc"] = DateTime.UtcNow;
                var temporary = Path.Combine(folder, $"recovery-{Guid.NewGuid():N}.tmp");
                try
                {
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        JsonSerializer.Serialize(stream, current);
                    File.Move(temporary, path, overwrite: true);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                return current;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("TrainingAttemptMonitor.CheckOwner failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private JsonObject? ReadReceipt(string path, Guid attemptId)
    {
        try
        {
            if (!File.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length is 0 or > 8192 || JsonNode.Parse(stream) is not JsonObject receipt ||
                !Guid.TryParse(receipt["attemptId"]?.ToString(), out var id) || id != attemptId ||
                receipt["submittedAtUtc"] is not JsonValue submitted || !submitted.TryGetValue<DateTime>(out _) ||
                receipt["updatedAtUtc"] is not JsonValue updated || !updated.TryGetValue<DateTime>(out _)) return null;
            return receipt;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("TrainingAttemptMonitor.ReadReceipt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
