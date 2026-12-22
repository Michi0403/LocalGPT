using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Links a benchmark continuation to its previous plan.</summary>
public sealed partial class ProviderModelBenchmarkService
{
    // Project only the binding from other plan files. Never open unrelated reports or task payloads.
    private sealed record PlanHeader(Guid RunId, DirectBenchmarkParent? DirectParent);
    private sealed record PlanEnvelope(PlanHeader? Report);

    private async Task<(SortedDictionary<int, DirectLink> Links, HashSet<Guid> Recovered)> ReadContinuationLinksAsync(
        Guid parentId, string ledger, CancellationToken token)
    {
        try
        {
            var links = new SortedDictionary<int, DirectLink>();
            var listed = new HashSet<Guid>();
            foreach (var file in new DirectoryInfo(ledger).EnumerateFiles("*.json"))
            {
                token.ThrowIfCancellationRequested();
                if (file.LinkTarget is not null || file.Length > 65536)
                    throw new InvalidDataException("Invalid continuation link.");
                var bytes = await File.ReadAllBytesAsync(file.FullName, token).ConfigureAwait(false);
                var link = JsonSerializer.Deserialize<DirectLink>(bytes, BenchmarkEvidenceJsonOptions);
                if (link?.Parent is null || file.Name.Length < 8 || !int.TryParse(file.Name.AsSpan(0, 8), out var number) ||
                    number < 1 || file.Name != $"{number:D8}-{link.Child:N}.json" ||
                    link.Parent.LinkOrdinal is { } recorded && recorded != number ||
                    !listed.Add(link.Child) || !links.TryAdd(number, link))
                    throw new InvalidDataException("Conflicting continuation links.");
            }

            // Even a contiguous log can be missing its last child after a partial restore.
            // The child's frozen plan precedes every provider call and preserves its order relative to retries.
            var recovered = new HashSet<Guid>();
            foreach (var folder in new DirectoryInfo(BenchmarkEvidenceRoot).EnumerateDirectories())
            {
                token.ThrowIfCancellationRequested();
                if (!Guid.TryParseExact(folder.Name, "N", out var id) || id == parentId || listed.Contains(id)) continue;
                if (folder.LinkTarget is not null) throw new InvalidDataException("Linked benchmark directory.");
                var plan = new FileInfo(Path.Combine(folder.FullName, BenchmarkEvidencePlanFileName));
                if (plan.LinkTarget is not null) throw new InvalidDataException("Linked benchmark plan.");
                if (!plan.Exists) continue;
                if (plan.Length > 33554432) throw new InvalidDataException("Oversized benchmark plan.");
                var stream = new FileStream(plan.FullName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                    BenchmarkParameters.EvidenceStreamBufferBytes, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await using var disposal = stream.ConfigureAwait(false);
                var envelope = await JsonSerializer.DeserializeAsync<PlanEnvelope>(stream, BenchmarkEvidenceJsonOptions, token)
                    .ConfigureAwait(false);
                if (envelope?.Report?.DirectParent is not { } binding || binding.RunId != parentId) continue;
                if (binding.LinkOrdinal is not { } number)
                {
                    // Older builds could stop between writing a plan and linking it, before any dispatch.
                    if (!File.Exists(Path.Combine(folder.FullName, BenchmarkEvidenceReportFileName)) &&
                        !folder.EnumerateFiles("task-*.json").Any()) continue;
                    throw new InvalidDataException("Restore the missing link for the older continuation before resuming.");
                }
                if (envelope.Report.RunId != id || number < 1 || !recovered.Add(id) || !links.TryAdd(number, new(id, binding)))
                    throw new InvalidDataException("Conflicting saved child plan.");
            }
            return (links, recovered);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.ReadContinuationLinksAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
