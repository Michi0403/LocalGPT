using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Separate estimates, measured tasks, and approved sources. Do not equate any of them with weight updates.</summary>
public sealed partial class ModelReadinessService(IDbContextFactory<LocalGptMemoryDbContext> database,
    IProviderModelBenchmarkService benchmarks, ILogger<ModelReadinessService> logger, IHttpClientFactory clients)
{
    internal sealed record Row(string Model, string Area, string Observation, string Next);
    internal string Fit(IReadOnlyList<CanIRunModelRecommendation> scores, string model, string? quantization)
    {
        try
        {
            if (scores.Count == 0) return "CanIRun.ai · no opt-in estimates loaded. Use Setup guide to review the hardware before sharing it.";
            var matches = scores.Where(s => s != null && new[] { s.ModelId, s.OllamaModelId, s.LmStudioModelId }
                .Any(name => !string.IsNullOrWhiteSpace(name) && name.Equals(model, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrEmpty(quantization) || string.Equals(quantization, s.Quantization, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (matches.Length != 1) return "CanIRun.ai · no unique matching estimate. Measure the installed model on the target device.";
            var item = matches[0];
            return $"CanIRun.ai estimate · {item.DeviceSlug} · {item.Grade} · {item.Score} · {item.Quantization} · {item.MemoryPlanSummary}";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.Fit failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string Summarize(MediaRunService.Measurement[] rows)
    {
        try
        {
            var local = rows.Where(x => !x.Imported).ToArray();
            var summary = local.Length == 0 ? "No local result in the latest 100 matching jobs." :
                $"{local.Count(x => x.Completed)} of {local.Length} local jobs completed. {local.Count(x => x.AdapterVerified)} with a GRAFT adapter receipt.";
            var failed = rows.FirstOrDefault(x => x.MemoryLimit);
            if (failed == null) return summary;
            var prior = rows.FirstOrDefault(x => x.Completed && x.Operation == failed.Operation && x.Device == failed.Device &&
                x.Imported == failed.Imported && x.Settings != failed.Settings && !string.IsNullOrWhiteSpace(x.Device));
            return summary + " A run hit its memory limit. " + (prior == null ?
                "Try a smaller frame size or fewer frames. Review the memory strategy before retrying." :
                $"Compare the completed {prior.Operation} run on {prior.Device} with {prior.Settings}. Check current free memory first.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.Summarize failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<List<ProviderModelBenchmarkReport>> ReadRecentAsync(CancellationToken token)
    {
        try
        {
            var archive = new List<ProviderModelBenchmarkReport>();
            foreach (var entry in await benchmarks.GetStoredEvidenceAsync(20, token))
            {
                try
                {
                    if (await benchmarks.LoadStoredEvidenceAsync(entry.RunId, token) is { } report) archive.Add(report);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                { logger.LogWarning("A benchmark archive could not be read ({Type}).", ex.GetType().Name); }
            }
            return archive;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.ReadRecentAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Shortlist only models with local, revision-matched evidence for the requested team or reviewer role.</summary>
    internal async Task<List<(MultiModelCouncilModelCandidate Model, int Pass, int Total)>> ReviewersAsync(
        IEnumerable<MultiModelCouncilModelCandidate> candidates, string? team, CancellationToken token)
    {
        try
        {
            var archive = await ReadRecentAsync(token);
            var ranked = new List<(MultiModelCouncilModelCandidate Model, int Pass, int Total)>();
            foreach (var model in candidates)
            {
                var route = model.ToReference();
                var pass = 0;
                var total = 0;
                foreach (var report in archive)
                {
                    if (report.NutsCalibrationCases is not { Count: > 0 } cases) continue;
                    foreach (var profile in (report.Targets ?? []).Where(t => Matches(t, route)).SelectMany(t => t.Profiles ?? []))
                    {
                        if (profile.Tasks?.Count != cases.Count) continue;
                        for (var index = 0; index < cases.Count; index++)
                        {
                            var test = cases[index];
                            if (test == null || profile.Tasks[index].NutsAnswerCorrect is not bool correct) continue;
                            if (!string.IsNullOrEmpty(team) ? !string.Equals(test.Team, team, StringComparison.OrdinalIgnoreCase) :
                                !(test.Role ?? "").Contains("review", StringComparison.OrdinalIgnoreCase) &&
                                !(test.Role ?? "").Contains("curat", StringComparison.OrdinalIgnoreCase) &&
                                !(test.Role ?? "").Contains("verif", StringComparison.OrdinalIgnoreCase)) continue;
                            total++;
                            if (correct) pass++;
                        }
                    }
                }
                if (total > 0) ranked.Add((model, pass, total));
            }
            return ranked.OrderByDescending(row => (row.Pass + 1d) / (row.Total + 2d))
                .ThenByDescending(row => row.Total).ThenBy(row => row.Model.SelectionKey, StringComparer.Ordinal).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.ReviewersAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<List<Row>> ReviewAsync(ProviderModelReference[] models, IReadOnlyList<CanIRunModelRecommendation> scores,
        string repository, CancellationToken token)
    {
        try
        {
            var rows = new List<Row>();
            var archive = await ReadRecentAsync(token);
            foreach (var model in models)
            {
                var name = model.ModelName + " · " + model.ProviderName + " · " + (Uri.TryCreate(model.Endpoint, UriKind.Absolute, out var host) ? host.Authority : "local");
                rows.Add(new(name, "Hardware estimate", Fit(scores, model.ModelName, model.Quantization), "Use Setup guide to compare devices."));
                var target = archive.SelectMany(r => r.Targets ?? []).FirstOrDefault(t => Matches(t,model));
                if (target == null)
                    rows.Add(new(name, "Device profile", "No matching route and verified revision in the latest 20 reports.", "Run a baseline on this host."));
                else foreach (var p in target.Profiles ?? [])
                    rows.Add(new(name, p.HardwareProfileName ?? p.ProfileName,
                        $"{p.Tasks?.Count(t => t.Succeeded) ?? 0}/{p.Tasks?.Count ?? 0} completed · {p.AverageTokensPerSecond:0.0} tokens/s · context {p.ContextTokens}",
                        $"Thinking · {p.ThinkingEffort?.ToString() ?? "default"}. Compare correctness separately."));
                var tests = archive.SelectMany(report => (report.Targets ?? []).Where(t => Matches(t,model))
                    .SelectMany(t => t.Profiles ?? []).SelectMany(p => (p.Tasks ?? []).Select((task,i) => new
                    {
                        task, category = report.NutsCalibrationCases is { } cases && cases.Count == p.Tasks?.Count && cases[i] != null
                            ? $"{cases[i].Team} {cases[i].Role} {cases[i].Family}" : ""
                    }))).Where(x => x.task.NutsAnswerCorrect.HasValue).ToArray();
                foreach (var area in new[] { "NUTS", "MCP", "DXFunction", "ACORN", "ZERG", "GRAFT", "Knowledge" })
                {
                    var group = tests.Where(x => area == "NUTS" || x.category.Split([' ','.','/','-', '_'],StringSplitOptions.RemoveEmptyEntries)
                        .Any(part => part.Equals(area, StringComparison.OrdinalIgnoreCase) ||
                            area == "DXFunction" && part.Equals("DXFunctions",StringComparison.OrdinalIgnoreCase))).ToArray();
                    var result = group.Length == 0 ? "No matching scored case" :
                        $"{group.Count(x => x.task.NutsAnswerCorrect == true)} / {group.Length} correct across profiles";
                    rows.Add(new(name, area, result, area switch
                    {
                        "MCP" => "Test a permitted server call. Pairing alone does not establish tool skill.",
                        "DXFunction" => "Verify the arguments and actual result of an approved call.",
                        "ACORN" => "Define the expected output and check the produced artifact.",
                        "ZERG" => "Check execution attempts against the ACORN contract.",
                        "GRAFT" => "Verify a deployed adapter on held-out media in Local AI runtimes.",
                        "Knowledge" => "Refresh the source and repeat a held-out question with and without retrieval.",
                        _ => "Compare held-out cases before and after each change."
                    }));
                }
            }
            var repo = repository.Trim();
            var segments = repo.Split('/');
            if (segments.Length != 2 || segments.Any(s => s.Length is < 1 or > 100 || s is "." or ".." ||
                s.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_' and not '.')))
                throw new ArgumentException("Enter an owner and repository.");
            await using var db = await database.CreateDbContextAsync(token);
            var github = $"https://github.com/{repo}/";
            var raw = $"https://raw.githubusercontent.com/{repo}/";
            var now = DateTime.UtcNow;
            var knowledge = db.CouncilKnowledgeEntries.AsNoTracking().Where(x => !x.IsArchived && x.SupersededByKnowledgeId == null &&
                (x.Source.StartsWith(github) || x.Source.StartsWith(raw)));
            var total = await knowledge.CountAsync(token);
            var usable = knowledge.Where(x => x.IsUserApproved && x.StalenessDetectedAtUtc == null && (x.ExpiresAtUtc == null || x.ExpiresAtUtc > now));
            var last = await usable.MaxAsync(x => (DateTime?)x.UpdatedAtUtc, token);
            rows.Add(new("Shared library", repo, $"{await usable.CountAsync(token)} of {total} approved, unexpired entries without a stale flag" +
                (last == null ? "" : $" · last local update {last:u}"),
                "Check upstream changes separately. Importing entries does not update weights or prove a model used them."));
            return rows;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.ReviewAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool Matches(ProviderModelBenchmarkTargetResult target, ProviderModelReference model)
    {
        try
        {
            return target?.Model != null && target.Model.StableId == model.StableId && !string.IsNullOrWhiteSpace(model.RevisionDigest) &&
        string.Equals(target.VerifiedRevisionDigest, model.RevisionDigest, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.Matches failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
