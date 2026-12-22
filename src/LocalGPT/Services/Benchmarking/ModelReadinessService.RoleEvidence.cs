using LocalGPT.BusinessObjects;
using LocalGPT.PublicSite;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Relates measured capabilities to a requested Council role.</summary>
public sealed partial class ModelReadinessService
{
    internal sealed record RouteEvidence(ProviderModelReference Model, int First, int Passed, int Graded,
        string Source, bool Eligible, bool Assigned)
    {
        public string Summary => Graded == 0 ? "No matching grades" :
            $"{First}/{Graded} first try · {Passed}/{Graded} overall · {Source}";
    }

    internal string[] EvidencePlatforms()
    {
        try
        {
            if (Results is null) _ = Specialists();
            return Results?.Models.Select(row => row.Platform).Distinct().Order().ToArray() ?? [];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.EvidencePlatforms failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string[] EvidenceRoles()
    {
        try
        {
            if (Results is null) _ = Specialists();
            return Results?.Roles.Select(r => r.Key).Where(key => key.StartsWith("council/", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).ToArray() ?? [];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.EvidenceRoles failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal RouteEvidence[] RoleEvidence(string teamKey, OrganicCouncilRoleDefinition role, string platform,
        IReadOnlyList<ProviderModelReference> candidates)
    {
        try
        {
            var reference = string.IsNullOrWhiteSpace(role.BenchmarkRoleKey) ? $"council/{teamKey}/{role.Role}" : role.BenchmarkRoleKey;
            var index = Results is { } snapshot ? Array.FindIndex(snapshot.Roles, r =>
                r.Key.Equals(reference, StringComparison.OrdinalIgnoreCase)) : -1;
            var rows = Results?.Models.Where(row => index >= 0 && row.Platform == platform && row.Recovery is null &&
                row.Scores[index] is { } score && score[0] > score[3]).ToLookup(r => r.Model, StringComparer.OrdinalIgnoreCase);
            var identity = new ProviderModelIdentity();
            var result = new List<RouteEvidence>();
            foreach (var model in candidates.DistinctBy(m => m.SelectionKey, StringComparer.OrdinalIgnoreCase))
            {
                var assigned = role.AssignedModelKeys.Any(key => identity.AreEquivalentSelectionKeys(key, model.SelectionKey));
                var eligible = model.IsReachable && model.CanParticipateInChat && model.IsLocal &&
                    model.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase);
                // No family, quantization or adapter fallback. A tag is evidence for shortlisting only.
                var matches = eligible ? rows?[model.ModelName].ToList() : null;
                var scores = matches is { Count: 1 } ? matches[0].Scores[index] : null;
                result.Add(new(model, scores?[2] ?? 0, scores?[1] ?? 0, scores is null ? 0 : scores[0] - scores[3],
                    platform, eligible, assigned));
            }
            return result.OrderByDescending(row => row.Graded > 0)
                .ThenByDescending(row => (row.First + 1d) / (row.Graded + 2d))
                .ThenByDescending(row => row.Passed).ThenBy(row => row.Model.ModelName, StringComparer.Ordinal).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.RoleEvidence failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
