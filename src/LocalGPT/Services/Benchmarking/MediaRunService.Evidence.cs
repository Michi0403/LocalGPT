using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Associates measurements with a media run.</summary>
public sealed partial class MediaRunService
{
    internal sealed record Measurement(string Operation, string Device, string Settings, DateTime At, double Seconds,
        bool Completed, bool MemoryLimit, bool AdapterVerified, bool Imported);

    internal bool Compatible(TaskKind kind, LocalAiModelInstallation model)
    {
        try
        {
            return model.Capabilities.Contains(kind.Capability) || kind.Capability == LocalAiCapability.SpeechSynthesis &&
        model.Capabilities.Contains(LocalAiCapability.AudioGeneration);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.Compatible failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Restrict the projection to one installation. Never show prompts, source paths or transcript text on a model card.
    internal async Task<Measurement[]> MeasurementsAsync(LocalAiModelInstallation model, CancellationToken token)
    {
        var matches = new List<Measurement>();
        var names = Kinds.Where(k => Compatible(k, model)).Select(k => k.Function).ToArray();
        await using var db = await database.CreateDbContextAsync(token);
        var rows = await db.DeferredDxAiInvocations.AsNoTracking()
            .Where(x => names.Contains(x.FunctionName) && x.LastAttemptAtUtc != null && x.CompletedAtUtc != null &&
                x.LastAttemptAtUtc >= model.InstalledAtUtc)
            .OrderByDescending(x => x.CompletedAtUtc).ThenBy(x => x.Id).Take(100)
            .Select(x => new { x.FunctionName, x.LastAttemptAtUtc, x.CompletedAtUtc, x.ParametersJson, x.ResultSummary, x.ResultStatus })
            .ToArrayAsync(token);
        foreach (var row in rows)
        {
            if (Read<Settings>(row.ParametersJson) is not { } settings || settings.ModelInstallationId != model.InstallationId) continue;
            var job = Read<Published>(row.ResultSummary) is { Succeeded: true, Value.Succeeded: true } result ? result.Value : null;
            var started = row.LastAttemptAtUtc!.Value;
            var seconds = (row.CompletedAtUtc!.Value - started).TotalSeconds;
            if (seconds < 0) continue;
            matches.Add(new(Kinds.Single(k => k.Function == row.FunctionName).Name, Device(job?.Metadata?.GetValueOrDefault("device")),
                Describe(settings), started, seconds, job != null, row.ResultStatus == "DeviceMemoryLimit",
                Digest(job?.Metadata?.GetValueOrDefault("graft_adapter_sha256")) != null, false));
        }
        try
        {
            foreach (var r in await ReadMeasurementsAsync(token))
            {
                if (r.Model != model.ModelId || !r.Revision.Equals(model.Revision, StringComparison.OrdinalIgnoreCase) ||
                    Kinds.FirstOrDefault(k => k.Capability == r.Capability) is not { } kind) continue;
                matches.Add(new(kind.Name, Device(r.Device), Describe(new(null,r.Width,r.Height,r.Steps,r.Frames,
                    r.FramesPerSecond,r.GuidanceScale,r.Seed)), r.StartedUtc, r.Seconds, r.Completed, r.MemoryLimit, false, true));
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        { logger.LogWarning("Optional benchmark receipts unavailable ({Type}).", ex.GetType().Name); }
        return matches.OrderByDescending(x => x.At).ToArray();
    }
}
