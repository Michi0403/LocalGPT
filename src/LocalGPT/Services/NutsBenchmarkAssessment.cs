using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Validates NUTS scenarios and scores model answers independently of model reviewers.</summary>
public sealed partial class NutsBenchmarkAssessment(
    ICouncilTeamConfigurationService teams,
    IProviderModelRuntimeService providerModels,
    ILogger<NutsBenchmarkAssessment> logger)
{
    internal const int MaximumScenarioCharacters = 262_144;
    internal const int MaximumCases = 256;
    internal const int MaximumAnswerProperties = 32;
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };
    private readonly JsonSerializerOptions EditorJsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    internal string Serialize(NutsBenchmarkScenario scenario)
    {
        try
        {
            return JsonSerializer.Serialize(scenario, EditorJsonOptions);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.Serialize failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal NutsBenchmarkScenario Parse(string json)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumScenarioCharacters)
                throw new ArgumentException($"Enter scenario JSON up to {MaximumScenarioCharacters:N0} characters.");

            try
            {
                return JsonSerializer.Deserialize<NutsBenchmarkScenario>(json, JsonOptions)
                    ?? throw new ArgumentException("Enter a scenario JSON object.");
            }
            catch (JsonException)
            {
                throw new ArgumentException("The scenario JSON could not be read. Check its structure and field values.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.Parse failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void ValidateDefinition(NutsBenchmarkScenario scenario)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(scenario);
            if (scenario.ScenarioId.HasValue != scenario.Revision.HasValue || scenario.ScenarioId == Guid.Empty || scenario.Revision is <= 0)
                throw new ArgumentException("Provide both a non-empty scenario ID and a positive revision, or omit both for an unversioned definition.");
            if (string.IsNullOrWhiteSpace(scenario.Name) || scenario.Name.Length > 120 || scenario.Cases is not { Count: > 0 and <= MaximumCases })
                throw new ArgumentException($"Provide a scenario name and between 1 and {MaximumCases} cases.");

            ValidateAttachments(scenario.Attachments);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var size = 0;
            foreach (var scenarioCase in scenario.Cases)
            {
                if (scenarioCase is null || string.IsNullOrWhiteSpace(scenarioCase.Name)
                    || scenarioCase.Name.Length > 120 || !names.Add(scenarioCase.Name.Trim())
                    || scenarioCase.Difficulty is { } level && (level.Level is < 2 or int.MaxValue ||
                        string.IsNullOrWhiteSpace(level.OriginalName) || level.OriginalName.Length > 120 ||
                        level.ParentSha256 is not { Length: 64 } || !level.ParentSha256.All(char.IsAsciiHexDigit))
                    || scenarioCase.Family is { } family && (string.IsNullOrWhiteSpace(family) || family.Length > 120)
                    || string.IsNullOrWhiteSpace(scenarioCase.TeamKey) || scenarioCase.TeamKey.Length > 120
                    || string.IsNullOrWhiteSpace(scenarioCase.Role) || scenarioCase.Role.Length > 120
                    || string.IsNullOrWhiteSpace(scenarioCase.Prompt) || scenarioCase.Prompt.Length > 12_000
                    || scenarioCase.Expected is not { Count: > 0 and <= MaximumAnswerProperties }
                    || scenarioCase.Expected.Any(pair => string.IsNullOrWhiteSpace(pair.Key)
                        || pair.Key.Length > 120 || pair.Value.ValueKind == JsonValueKind.Undefined))
                    throw new ArgumentException($"Every case needs a unique name, Council team key, role, prompt and 1–{MaximumAnswerProperties} expected JSON properties.");

                var prompt = Exercise(scenarioCase, scenario.Attachments);
                if (prompt.Length > 12_000)
                    throw new ArgumentException("The case and its attached reference data exceed the 12,000-character exercise limit.");
                size += prompt.Length + scenarioCase.Expected.Sum(pair => pair.Key.Length + pair.Value.GetRawText().Length);
                if (size > MaximumScenarioCharacters)
                    throw new ArgumentException("The combined case prompts and answer keys exceed the scenario size limit.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.ValidateDefinition failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal IReadOnlyList<ProviderModelBenchmarkTaskDefinition> CreateTasks(NutsBenchmarkScenario scenario)
    {
        try
        {
            return scenario.Cases.Select(scenarioCase => new ProviderModelBenchmarkTaskDefinition
        {
            Name = scenarioCase.Name.Trim(),
            Prompt = $"{Exercise(scenarioCase, scenario.Attachments).Trim()}\n\nReturn one JSON object without Markdown or surrounding prose.",
            ExpectJson = true,
            ExpectedJson = scenarioCase.Expected
        }).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.CreateTasks failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal NutsBenchmarkScenario Freeze(NutsBenchmarkScenario scenario, ProviderModelBenchmarkReport report)
    {
        try
        {
            ValidateDefinition(scenario);
            var definition = JsonSerializer.SerializeToUtf8Bytes(scenario, JsonOptions);
            // Keep scoring, revision attribution and held-out evidence bound to the definition that was dispatched.
            var snapshot = JsonSerializer.Deserialize<NutsBenchmarkScenario>(definition, JsonOptions)!;
            ValidateDefinition(snapshot);
            report.NutsScenarioName = snapshot.Name.Trim();
            report.NutsScenarioIdentity = new(snapshot.ScenarioId, snapshot.Revision, Convert.ToHexString(SHA256.HashData(definition)));
            report.NutsCalibrationCases = snapshot.Cases.Select(item => new NutsCalibrationCase(
                new NutsTaskText(item.TeamKey).Normalized, new NutsTaskText(item.Role).Normalized,
                item.Family == null ? null : new NutsTaskText(item.Family).Normalized, new NutsTaskText(item.Prompt).Sha256)).ToList();
            if (snapshot.HeldOut)
            {
                var caseData = snapshot.Attachments is { Count: > 0 }
                    ? JsonSerializer.SerializeToUtf8Bytes(new { snapshot.Cases, snapshot.Attachments }, JsonOptions)
                    : JsonSerializer.SerializeToUtf8Bytes(snapshot.Cases, JsonOptions);
                report.NutsHeldOutScenarioSha256 = Convert.ToHexString(SHA256.HashData(caseData));
            }
            return snapshot;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.Freeze failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Record(NutsBenchmarkScenario scenario, ProviderModelBenchmarkReport report)
    {
        try
        {
            var roleCases = scenario.Cases.GroupBy(item => (Team: item.TeamKey.Trim().ToUpperInvariant(), Role: item.Role.Trim().ToUpperInvariant())).ToList();
            var qualified = new List<(NutsRoleEvidence Evidence, long DurationMilliseconds)>();
            foreach (var target in report.Targets)
            foreach (var profile in target.Profiles)
            {
                var results = profile.Tasks.ToDictionary(task => task.TaskName, StringComparer.OrdinalIgnoreCase);
                foreach (var role in roleCases)
                {
                    var passed = 0;
                    long durationMilliseconds = 0;
                    var gaps = new List<string>();
                    var unmeasured = new List<string>();
                    foreach (var item in role)
                    {
                        var name = item.Name.Trim();
                        if (!results.TryGetValue(name, out var result) || !string.IsNullOrEmpty(result.Error) || result.NutsAnswerCorrect is null)
                            unmeasured.Add(name);
                        else if (result.NutsAnswerCorrect == true)
                        {
                            passed++;
                            durationMilliseconds += result.TotalMilliseconds;
                        }
                        else
                            gaps.Add(name);
                    }

                    var definition = role.First();
                    var evidence = new NutsRoleEvidence(target.Model.SelectionKey, target.Model.DisplayName,
                        profile.ProfileName, definition.TeamKey.Trim(), definition.Role.Trim(), passed, gaps, unmeasured)
                    {
                        ContextTokens = profile.ContextTokens,
                        OutputTokens = profile.OutputTokens,
                        OllamaNumGpu = profile.OllamaNumGpu,
                        PassedCaseMilliseconds = passed > 0 ? durationMilliseconds : null
                    };
                    report.NutsRoleEvidence.Add(evidence);
                    if (passed >= 2 && gaps.Count == 0 && unmeasured.Count == 0)
                        qualified.Add((evidence, durationMilliseconds > 0 ? durationMilliseconds : long.MaxValue));
                }
            }

            report.NutsRoleRecommendations = qualified
                .GroupBy(candidate => (candidate.Evidence.TeamKey.ToUpperInvariant(), candidate.Evidence.Role.ToUpperInvariant()))
                .Select(group => group.OrderBy(candidate => candidate.DurationMilliseconds)
                    .ThenBy(candidate => candidate.Evidence.ModelSelectionKey, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(candidate => candidate.Evidence.ProfileName, StringComparer.OrdinalIgnoreCase)
                    .First().Evidence)
                .ToList();
            AnnotateRoleEvidence(report, scenario.HeldOut);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.Record failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Older reports retained format verdicts on the individual tasks. Project those flags without
    // rewriting the archive, rescoring model text or changing qualification and recommendation totals.
    internal void AnnotateRoleEvidence(ProviderModelBenchmarkReport report, bool heldOut)
    {
        try
        {
            var rows = report.NutsRoleEvidence;
            if (rows.Count == 0)
                return;
            var profiles = report.Targets.SelectMany(target => target.Profiles.Select(profile => new
                {
                    Key = (target.Model.SelectionKey, profile.ProfileName, profile.ContextTokens, profile.OutputTokens, profile.OllamaNumGpu),
                    Tasks = profile.Tasks.ToLookup(task => task.TaskName, StringComparer.OrdinalIgnoreCase)
                })).ToLookup(item => item.Key, item => item.Tasks);
            var comparable = new List<int>();
            var roleTasks = report.PlannedTasksPerProfile is { } names && report.NutsCalibrationCases is { } calibration &&
                names.Count == calibration.Count && names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Count
                ? calibration.Zip(names).ToLookup(pair => (pair.First.Team, pair.First.Role), pair => pair.Second)
                : null;
            for (var index = 0; index < rows.Count; index++)
            {
                var row = rows[index];
                rows[index] = row with { InvalidFormatCases = null, WrongContentCases = null, FormatRecovery = null };
                if (row.ContextTokens is not > 0 || row.OutputTokens is not > 0)
                    continue;
                var matches = profiles[(row.ModelSelectionKey, row.ProfileName, row.ContextTokens.Value, row.OutputTokens.Value, row.OllamaNumGpu)];
                if (matches.Count() != 1)
                    continue;
                var tasks = matches.Single();
                var invalid = new List<string>();
                var wrong = new List<string>();
                foreach (var name in row.CapabilityGaps)
                {
                    var receipts = tasks[name];
                    if (receipts.Count() != 1 || receipts.Single() is not { NutsAnswerCorrect: false, NutsResponseFormatValid: bool valid } receipt ||
                        receipt.Failure is not (null or ProviderBenchmarkTaskFailure.WrongAnswer or ProviderBenchmarkTaskFailure.InvalidResponseFormat) ||
                        receipt.Succeeded || receipt.AnswerCorrect == true || receipt.ResponseCompleted == false ||
                        valid && receipt.Failure == ProviderBenchmarkTaskFailure.InvalidResponseFormat || !string.IsNullOrEmpty(receipt.Error))
                        continue;
                    (valid ? wrong : invalid).Add(name);
                }
                if (invalid.Count + wrong.Count != row.CapabilityGaps.Count)
                    continue;
                rows[index] = rows[index] with { InvalidFormatCases = invalid, WrongContentCases = wrong };
                if (row.UnmeasuredCases.Count != 0 || roleTasks is null)
                    continue;
                // A saved pass count cannot prove that the same cases passed. Check every
                // receipt for this role against the frozen task order before comparing gaps.
                var expected = roleTasks[(new NutsTaskText(row.TeamKey).Normalized, new NutsTaskText(row.Role).Normalized)];
                var gaps = row.CapabilityGaps.ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (gaps.Count == row.CapabilityGaps.Count && expected.Count() == row.Passed + gaps.Count &&
                    expected.Count(gaps.Contains) == gaps.Count && expected.All(name => gaps.Contains(name) || VerifiedPass(tasks[name])))
                    comparable.Add(index);
            }
            if (!heldOut && string.IsNullOrEmpty(report.NutsHeldOutScenarioSha256))
                CompareBudgets(rows, comparable);

            bool VerifiedPass(IEnumerable<ProviderModelBenchmarkTaskResult> receipts) =>
                receipts.Count() == 1 && receipts.Single() is { NutsAnswerCorrect: true, NutsResponseFormatValid: true,
                    Succeeded: true, Failure: null, ResponseCompleted: not false, AnswerCorrect: not false } pass &&
                string.IsNullOrEmpty(pass.Error);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.AnnotateRoleEvidence failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Compare only profiles from this exact target and scenario. An invalid reply becoming parseable
    // is insufficient. The answer must pass, and every previously successful case must still pass.
    private void CompareBudgets(List<NutsRoleEvidence> rows, List<int> comparable)
    {
        try
        {
            var groups = comparable.Select(index => (row: rows[index], index))
                .GroupBy(item => (item.row.ModelSelectionKey, item.row.TeamKey, item.row.Role, item.row.OllamaNumGpu,
                    Cases: item.row.Passed + item.row.CapabilityGaps.Count));
            foreach (var group in groups)
            {
                foreach (var (source, index) in group)
                {
                    if (source.InvalidFormatCases is not { Count: > 0 } invalid)
                        continue;
                    var previousGaps = source.CapabilityGaps.ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var recovery = group.Where(item => item.row.Passed > source.Passed && item.row.CapabilityGaps.All(previousGaps.Contains)
                            && (item.row.ContextTokens != source.ContextTokens || item.row.OutputTokens != source.OutputTokens))
                        .Select(item => new NutsFormatRecovery(item.row.ProfileName, item.row.ContextTokens!.Value, item.row.OutputTokens!.Value,
                            invalid.Count(name => !item.row.CapabilityGaps.Contains(name, StringComparer.OrdinalIgnoreCase))))
                        .Where(candidate => candidate.RecoveredCases > 0)
                        .OrderByDescending(candidate => candidate.RecoveredCases)
                        .ThenBy(candidate => candidate.ContextTokens).ThenBy(candidate => candidate.OutputTokens)
                        .ThenBy(candidate => candidate.ProfileName, StringComparer.Ordinal).FirstOrDefault();
                    if (recovery is not null)
                        rows[index] = source with { FormatRecovery = recovery };
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.CompareBudgets failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Checks role keys against the current Council configuration before provider calls begin.</summary>
    internal async Task ValidateRolesAsync(NutsBenchmarkScenario scenario, CancellationToken cancellationToken)
    {
        try
        {
            var configured = (await teams.GetTeamsAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
                .ToDictionary(team => team.Key, StringComparer.OrdinalIgnoreCase);
            if (scenario.Cases.Any(item => !configured.TryGetValue(item.TeamKey.Trim(), out var team)
                || !team.Roles.Any(role => role.Role.Equals(item.Role.Trim(), StringComparison.OrdinalIgnoreCase)
                    && role.HumanParticipationMode != HumanParticipationMode.HumanOnly)))
                throw new ArgumentException("Every case must reference an enabled Council team and an existing AI role. Check the team keys and role names in Council Teams.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not ArgumentException)
        {
            logger.LogError(exception, "Checking NUTS scenario roles failed.");
            throw;
        }
    }

    /// <summary>Lists measured recommendations that can add a model to an enabled AI role.</summary>
    internal async Task<IReadOnlyList<NutsRoleEvidence>> GetAssignableAsync(ProviderModelBenchmarkReport report, CancellationToken cancellationToken)
    {
        try
        {
            if (report.NutsRoleRecommendations.Count == 0 || !string.IsNullOrEmpty(report.NutsHeldOutScenarioSha256))
                return [];

            var enabledTeams = (await teams.GetTeamsAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
                .Where(team => team.IsEnabled && !team.IsDeleted)
                .ToDictionary(team => team.Key, StringComparer.OrdinalIgnoreCase);
            var installedModels = (await providerModels.GetCandidatesAsync(cancellationToken).ConfigureAwait(false))
                .Where(model => model.IsInstalled)
                .Select(model => model.SelectionKey)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            return report.NutsRoleRecommendations.Where(recommendation => installedModels.Contains(recommendation.ModelSelectionKey)
                && enabledTeams.TryGetValue(recommendation.TeamKey, out var team)
                && FindAssignableRole(team, recommendation.Role, recommendation.ModelSelectionKey) is not null).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.GetAssignableAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Queues one review per preset using the same approval inbox as other LocalGPT operations.</summary>
    internal async Task<(IReadOnlyList<NutsRoleEvidence> Queued, string Status)> RequestApprovalsAsync(
        IDxAiFunctionRegistry registry, Guid benchmarkId, IReadOnlyList<NutsRoleEvidence> selection, CancellationToken cancellationToken)
    {
        try
        {
            var queued = new List<NutsRoleEvidence>();
            var errors = new List<string>();
            var requests = 0;
            foreach (var group in selection.GroupBy(item => item.TeamKey, StringComparer.OrdinalIgnoreCase))
            {
                var result = await registry.InvokeAsync(NutsRoleAssignmentFunction.FunctionName, new DxAiFunctionInvocationRequest
                {
                    Parameters = JsonSerializer.SerializeToElement(new
                    {
                        benchmarkId,
                        preset = group.Key,
                        values = group.OrderBy(item => item.Role, StringComparer.OrdinalIgnoreCase)
                            .ToDictionary(item => item.Role, item => item.ModelSelectionKey, StringComparer.OrdinalIgnoreCase)
                    }),
                    RequestedBy = "NUTS benchmark"
                }, cancellationToken).ConfigureAwait(false);
                if (result.Status == "HumanApprovalPending")
                {
                    queued.AddRange(group);
                    requests++;
                }
                else
                {
                    errors.Add($"{group.Key}: {result.Error}");
                }
            }

            var status = requests > 0 ? $"{requests} preset approval request(s) waiting in the Human Collaboration Inbox." : string.Empty;
            return (queued, string.Join(" ", new[] { status }.Concat(errors).Where(message => message.Length > 0)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.RequestApprovalsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Adds approved model identities while retaining current role membership and selection policies.</summary>
    internal async Task<string> AddApprovedModelsAsync(
        ProviderModelBenchmarkReport report, string teamKey, IReadOnlyDictionary<string, string> assignments,
        CancellationToken cancellationToken)
    {
        try
        {
            if (assignments.Count == 0 || !string.IsNullOrEmpty(report.NutsHeldOutScenarioSha256)
                || assignments.Any(assignment => !report.NutsRoleRecommendations.Any(item =>
                    item.TeamKey.Equals(teamKey, StringComparison.OrdinalIgnoreCase)
                    && item.Role.Equals(assignment.Key, StringComparison.OrdinalIgnoreCase)
                    && item.ModelSelectionKey.Equals(assignment.Value, StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Every requested assignment must match a completed NUTS recommendation.");

            var installed = (await providerModels.GetCandidatesAsync(cancellationToken).ConfigureAwait(false))
                .Where(model => model.IsInstalled).Select(model => model.SelectionKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var team = await teams.FindTeamAsync(teamKey, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The Council preset is no longer enabled.");
            var added = 0;
            foreach (var (roleName, model) in assignments)
            {
                var role = team.Roles.SingleOrDefault(item => item.Role.Equals(roleName, StringComparison.OrdinalIgnoreCase));
                if (role is not null && role.AssignedModelKeys.Contains(model, StringComparer.OrdinalIgnoreCase))
                    continue;
                if (!installed.Contains(model) || FindAssignableRole(team, roleName, model) is null)
                    throw new InvalidOperationException("The role or the recommended model is no longer available. Review the assignment again.");
                role!.AssignedModelKeys.Add(model);
                added++;
            }
            return added == 0 ? team.Key : await SaveTeamAsync(team, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.AddApprovedModelsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Finds an AI role that can accept this provider-qualified model.</summary>
    private OrganicCouncilRoleDefinition? FindAssignableRole(OrganicCouncilTeamDefinition team, string roleName, string model)
    {
        try
        {
            return team.Roles.SingleOrDefault(role => role.Role.Equals(roleName, StringComparison.OrdinalIgnoreCase)
            && role.HumanParticipationMode != HumanParticipationMode.HumanOnly
            && !role.AssignedModelKeys.Contains(model, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.FindAssignableRole failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<OrganicCouncilTeamDefinition> SaveRoleDefaultAsync(string teamKey, string roleName, string modelKey, CancellationToken cancellationToken,
        string reviewedAdapterDigest = "")
    {
        try
        {
            var team = await teams.FindTeamAsync(teamKey, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The recommended team is unavailable.");
            string? approvedSeedCopyKey = null;
            if (team.IsSystemSeed && reviewedAdapterDigest.Length != 0)
            {
                var identity = JsonSerializer.SerializeToUtf8Bytes(new[] { team.Key, roleName, modelKey, reviewedAdapterDigest });
                approvedSeedCopyKey = $"{team.Key}-adapter-{Convert.ToHexStringLower(SHA256.HashData(identity))[..16]}";
                var existingCopy = await teams.FindTeamAsync(approvedSeedCopyKey, cancellationToken).ConfigureAwait(false);
                if (existingCopy is not null)
                {
                    if (HasReviewedRole(existingCopy, roleName, modelKey, reviewedAdapterDigest))
                        return existingCopy;
                    throw new InvalidOperationException($"The user-owned Council team '{existingCopy.DisplayName}' ({existingCopy.Key}) already exists with different settings. Review that team before assigning the adapter again.");
                }
            }
            if (HasReviewedRole(team, roleName, modelKey, reviewedAdapterDigest))
                return team;
            var role = FindUnassignedRole(team, roleName);
            if (role is null)
                throw new InvalidOperationException("The role already has a selection policy or is unavailable.");

            SetRoleDefault(role, modelKey, reviewedAdapterDigest);
            return await teams.SaveAsync(new SaveCouncilTeamConfigurationRequest
            {
                Team = team,
                IsEnabled = team.IsEnabled,
                UserConfirmed = true,
                ApprovedSeedCopyKey = approvedSeedCopyKey
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Saving a measured Council role default was canceled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Saving a measured Council role default failed.");
            throw;
        }
    }

    private bool HasReviewedRole(OrganicCouncilTeamDefinition team, string roleName, string modelKey, string digest)
    {
        try
        {
            return team.Roles.Any(role => role.Role.Equals(roleName, StringComparison.OrdinalIgnoreCase)
            && role.HumanParticipationMode != HumanParticipationMode.HumanOnly
            && role.AiSelectionMode == CouncilRoleAiSelectionMode.AssignedModels
            && role.AssignedModelKeys.Contains(modelKey, StringComparer.OrdinalIgnoreCase)
            && role.ReviewedAdapterModelKey.Equals(modelKey, StringComparison.OrdinalIgnoreCase)
            && role.ReviewedAdapterDigest.Equals(digest, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.HasReviewedRole failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private OrganicCouncilRoleDefinition? FindUnassignedRole(OrganicCouncilTeamDefinition team, string roleName)
    {
        try
        {
            return team.Roles.SingleOrDefault(role => role.Role.Equals(roleName, StringComparison.OrdinalIgnoreCase)
            && role.HumanParticipationMode != HumanParticipationMode.HumanOnly
            && role.AiSelectionMode == CouncilRoleAiSelectionMode.AllSelected
            && role.AssignedModelKeys.Count == 0);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.FindUnassignedRole failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void SetRoleDefault(OrganicCouncilRoleDefinition role, string modelKey, string reviewedAdapterDigest)
    {
        try
        {
            role.AiSelectionMode = CouncilRoleAiSelectionMode.AssignedModels;
            role.AssignedModelKeys = [modelKey];
            role.ReviewedAdapterModelKey = reviewedAdapterDigest.Length == 0 ? string.Empty : modelKey;
            role.ReviewedAdapterDigest = reviewedAdapterDigest;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.SetRoleDefault failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string> SaveTeamAsync(OrganicCouncilTeamDefinition team, CancellationToken cancellationToken)
    {
        try
        {
            var saved = await teams.SaveAsync(new SaveCouncilTeamConfigurationRequest
            {
                Team = team,
                IsEnabled = team.IsEnabled,
                UserConfirmed = true
            }, cancellationToken).ConfigureAwait(false);
            return saved.Key;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.SaveTeamAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal (bool FormatValid, bool Correct) AssessAnswer(string response, IReadOnlyDictionary<string, JsonElement> expected)
    {
        try
        {
            try
            {
                var normalized = response.Trim();
                if (normalized.StartsWith("```", StringComparison.Ordinal) && normalized.EndsWith("```", StringComparison.Ordinal))
                {
                    var firstLine = normalized.IndexOf('\n');
                    if (firstLine < 0 || firstLine >= normalized.Length - 3)
                        return (false, false);
                    var fenceLanguage = normalized[3..firstLine].Trim();
                    if (fenceLanguage.Length != 0 && !fenceLanguage.Equals("json", StringComparison.OrdinalIgnoreCase))
                        return (false, false);
                    normalized = normalized[(firstLine + 1)..^3].Trim();
                }
                using var document = JsonDocument.Parse(normalized, new JsonDocumentOptions { AllowDuplicateProperties = false });
                var answer = document.RootElement;
                var formatValid = answer.ValueKind == JsonValueKind.Object;
                return (formatValid, formatValid && expected.All(pair =>
                    answer.TryGetProperty(pair.Key, out var value) && JsonElement.DeepEquals(value, pair.Value)));
            }
            catch (JsonException)
            {
                return (false, false);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.AssessAnswer failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
