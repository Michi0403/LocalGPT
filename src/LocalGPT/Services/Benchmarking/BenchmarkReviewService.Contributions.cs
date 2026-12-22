using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Prepares reviewed benchmark results for voluntary contribution.</summary>
internal sealed partial class BenchmarkReviewService
{
    private string PublicThinking(OllamaThinkingChoice? effort)
    {
        try
        {
            return effort switch
    {
        { Level: "low" or "medium" or "high" } => effort.Level,
        { Level: null, Enabled: true } => "on",
        { Level: null, Enabled: false } => "off",
        _ => "unrecorded"
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkReviewService.PublicThinking failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Build an allowlisted projection from independently replayed task receipts. Never serialize
    // the report, user scenario, provider references, local paths, task answers or run identity.
    internal async Task<string> ContributionAsync(ProviderModelBenchmarkReport report, string model,
        string device, int memoryGiB, CancellationToken token)
    {
        try
        {
            if (report.Disposition != ProviderBenchmarkRunDisposition.Completed || report.ExecutionKind != "DirectProvider" ||
                report.NutsScenarioIdentity is null || !string.IsNullOrEmpty(report.NutsHeldOutScenarioSha256))
                throw new InvalidDataException("Choose a completed public direct NUTS assessment.");
            if (device.Length is < 2 or > 64 || !char.IsAsciiLetterOrDigit(device[0]) ||
                device.Any(c => !char.IsAsciiLetterOrDigit(c) && !" ._+-".Contains(c)) || memoryGiB is < 1 or > 65536 ||
                model.Length is < 1 or > 96 || !char.IsAsciiLetterOrDigit(model[0]) ||
                model.Any(c => !char.IsAsciiLetterOrDigit(c) && !"._:/-".Contains(c)) || model.Contains("..") || model.Contains("//"))
                throw new InvalidDataException("Enter a public model tag, generic hardware family and memory in GiB.");
            var matches = report.Targets.Where(t => t.Model.ModelName == model && t.Model.ProviderKind == ProviderModelKinds.Ollama).ToArray();
            if (matches.Length != 1) throw new InvalidDataException("The tag must identify exactly one Ollama target in this report.");
            var target = matches[0];
            var key = target.Model.SelectionKey;
            foreach (var name in new[] { "DefaultTeamsScenario", "StockV1", "StockV2" })
            {
                var scenario = assessment.Parse(new BenchmarkResources(diagnosticLogger).Text(name));
                var frozen = new ProviderModelBenchmarkReport();
                assessment.Freeze(scenario, frozen);
                if (frozen.NutsScenarioIdentity != report.NutsScenarioIdentity) continue;
                var rows = new Dictionary<ProviderBenchmarkPlannedProfile, (char[] Marks, int Retries)>();
                var review = await ReviewAsync(report.RunId, scenario, null, token, (profile, _, _, task) =>
                {
                    if (profile.TargetSelectionKey != key) return;
                    var (marks, retries) = rows.GetValueOrDefault(profile);
                    marks ??= new char[scenario.Cases.Count];
                    marks[task.TaskOrdinal - 1] = task.NutsAnswerCorrect switch
                    {
                        true when task.AttemptCount == 1 => '0',
                        true => '1',
                        false when task.NutsResponseFormatValid == false => '2',
                        false => '3',
                        null => '4'
                    };
                    rows[profile] = (marks, checked(retries + Math.Max(0, task.AttemptCount - 1)));
                }).ConfigureAwait(false);
                if (review.Summary.Continuation.Disposition != "Completed" || rows.Count is < 1 or > 128 ||
                    rows.Count != target.Profiles.Count || rows.Values.Any(row => row.Marks.Contains((char)0)))
                    throw new InvalidDataException("The public receipt matrix is incomplete.");
                var profiles = rows.OrderBy(r => r.Key.ContextTokens).ThenBy(r => r.Key.OutputTokens)
                    .Select(r => new
                    {
                        context = r.Key.ContextTokens, output = r.Key.OutputTokens,
                        thinking = PublicThinking(target.Profiles.Single(p => p.ProfileName == r.Key.ProfileName &&
                            p.ContextTokens == r.Key.ContextTokens && p.OutputTokens == r.Key.OutputTokens &&
                            p.OllamaNumGpu == r.Key.OllamaNumGpu).ThinkingEffort),
                        outcomes = new string(r.Value.Marks), retryCalls = r.Value.Retries
                    }).ToArray();
                if (profiles.DistinctBy(p => (p.context, p.output, p.thinking)).Count() != profiles.Length)
                    throw new InvalidDataException("Multiple settings share a public profile identity. Review the run privately.");
                return JsonSerializer.Serialize(new
                {
                    schema = 1, scenario = name, definition = frozen.NutsScenarioIdentity!.Sha256,
                    device, memoryGiB, model, profiles
                }, new JsonSerializerOptions { WriteIndented = true });
            }
            throw new InvalidDataException("Use the unchanged public default team or stock v1/v2 exercises. Custom cases stay private.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkReviewService.ContributionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
