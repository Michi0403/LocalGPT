using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services.ConfigurationSteward;

/// <summary>
/// Applies a human-approved configuration repair option. Every change first re-reads the stored value and compares it
/// with the value observed by the finding; one mismatch rolls the whole option back. After a commit the runtime policy
/// snapshot is reloaded so running services see the repaired values.
/// </summary>
/// <param name="dbContextFactory">LocalGPT database used for the compare-and-set transaction.</param>
/// <param name="runtimePolicy">Runtime policy snapshot reloaded after a committed repair.</param>
/// <param name="roleIndex">Searchable model-assignment index synchronized after approved team changes.</param>
/// <param name="logger">Logger for repair diagnostics; changed values are logged because they are configuration, not secrets.</param>
public sealed class ConfigurationRepairApplier(
    IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory,
    ILocalGptRuntimePolicyDataService runtimePolicy,
    CouncilRoleAssignmentIndexService roleIndex,
    ILogger<ConfigurationRepairApplier> logger) : IConfigurationRepairApplier
{
    /// <inheritdoc />
    public async Task<ConfigurationRepairOutcome> ApplyAsync(ConfigurationFinding finding, ConfigurationRepairOption option, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(finding);
            ArgumentNullException.ThrowIfNull(option);
            var outcome = new ConfigurationRepairOutcome { FindingKey = finding.Key, SelectedOptionKey = option.Key };
            var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using var dbDisposal = db.ConfigureAwait(false);
            var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using var transactionDisposal = transaction.ConfigureAwait(false);
            foreach (var change in option.Changes)
            {
                if (change.TargetKind == ConfigurationRepairChange.ProjectReleaseKind)
                {
                    if (option.Changes.Count != 1 || !Guid.TryParseExact(change.TargetKey, "D", out var id) ||
                        finding.Key != $"{ProjectReleasePreferenceCheck.Scope}:{id:D}" || change.NewValue != option.Key)
                        throw new InvalidDataException("A release preference requires one approved project option.");
                    var project = await db.LocalGptProjects.SingleOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);
                    if (project is null || project.IsArchived ||
                        change.ExpectedCurrentValue != $"{project.UpdatedAtUtc.Ticks}:{project.PlanRemoteGitSync}:{project.PlanGitHubReleases}")
                    {
                        await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                        outcome.Status = ConfigurationRepairOutcome.StateChanged;
                        outcome.Message = "Project changed or was archived. Review the current preferences again.";
                        return outcome;
                    }
                    (project.PlanRemoteGitSync, project.PlanGitHubReleases) = change.NewValue switch
                    {
                        "local" => (false, false), "sync" => (true, false),
                        "releases" => (false, true), "both" => (true, true),
                        _ => throw new InvalidDataException("Unknown project release preference.")
                    };
                    project.UpdatedAtUtc = DateTime.UtcNow;
                    outcome.AppliedChanges.Add($"Project {id:D} release planning = {option.Key}");
                    continue;
                }
                if (change.TargetKind == ConfigurationRepairChange.CouncilTeamRolesKind)
                {
                    var team = await db.CouncilTeamConfigurations.SingleOrDefaultAsync(item =>
                        item.Key == change.TargetKey, cancellationToken).ConfigureAwait(false);
                    if (team is null || team.IsSystemSeed || team.IsDeleted || !team.IsEnabled ||
                        !string.Equals(team.RolesJson, change.ExpectedCurrentValue, StringComparison.Ordinal))
                    {
                        await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                        outcome.Status = ConfigurationRepairOutcome.StateChanged;
                        outcome.Message = "The selected team is missing, protected as a system seed or changed since diagnosis; no roles were changed.";
                        outcome.AppliedChanges.Clear();
                        return outcome;
                    }

                    var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
                    var before = JsonSerializer.Deserialize<List<OrganicCouncilRoleDefinition>>(team.RolesJson, jsonOptions)
                        ?? throw new InvalidDataException("Saved Council roles are not a valid list.");
                    var after = JsonSerializer.Deserialize<List<OrganicCouncilRoleDefinition>>(change.NewValue, jsonOptions)
                        ?? throw new InvalidDataException("Approved Council roles are not a valid list.");
                    if (before.Count != after.Count || before.Count == 0 ||
                        before.Where((role, index) =>
                            !string.Equals(role.Role, after[index].Role, StringComparison.OrdinalIgnoreCase)).Any())
                        throw new InvalidDataException("A steward model repair may not change the team's role inventory.");
                    // The approval authorizes only changing provider-qualified model keys,
                    // not role permissions, prompts, policies or execution modes.
                    var normalizedBefore = JsonSerializer.Deserialize<List<OrganicCouncilRoleDefinition>>(team.RolesJson, jsonOptions)!;
                    for (var index = 0; index < before.Count; index++)
                        normalizedBefore[index].AssignedModelKeys = after[index].AssignedModelKeys.ToList();
                    if (JsonSerializer.Serialize(normalizedBefore, jsonOptions) !=
                        JsonSerializer.Serialize(after, jsonOptions))
                        throw new InvalidDataException("A steward model repair may not modify non-model role configuration.");
                    var changedRoles = before.Where((role, index) =>
                        !role.AssignedModelKeys.SequenceEqual(after[index].AssignedModelKeys, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (changedRoles.Count != 1)
                        throw new InvalidDataException("A steward model repair must replace one exact role assignment.");

                    team.RolesJson = change.NewValue;
                    team.IsUserModified = true;
                    team.UpdatedAtUtc = DateTime.UtcNow;
                    await roleIndex.SynchronizeAsync(db, new OrganicCouncilTeamDefinition
                    {
                        Key = team.Key, Roles = after, IsDeleted = team.IsDeleted
                    }, cancellationToken).ConfigureAwait(false);
                    outcome.AppliedChanges.Add($"{team.Key}: approved exact provider-model replacement in role {changedRoles[0].Role}");
                    continue;
                }
                var row = await db.SystemVariables.SingleOrDefaultAsync(item => item.Name == change.TargetKey, cancellationToken).ConfigureAwait(false);
                if (row is null || !string.Equals(row.ValueString, change.ExpectedCurrentValue, StringComparison.Ordinal))
                {
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    logger.LogWarning(
                        "Configuration repair {FindingKey}/{OptionKey} was not applied: {Target} changed after the finding (row {RowState}). Run the diagnosis again.",
                        finding.Key, option.Key, change.TargetKey, row is null ? "missing" : "value differs");
                    outcome.Status = ConfigurationRepairOutcome.StateChanged;
                    outcome.Message = $"{change.TargetKey} changed after the diagnosis; nothing was changed. Run the diagnosis again and decide on the current value.";
                    outcome.AppliedChanges.Clear();
                    return outcome;
                }

                var newValue = change.TargetKind switch
                {
                    ConfigurationRepairChange.SystemVariableKind => change.NewValue,
                    ConfigurationRepairChange.RuntimeCollectionAddKind => AddCollectionItem(row.ValueString, change.NewValue),
                    _ => throw new InvalidOperationException($"Unsupported configuration change kind '{change.TargetKind}'.")
                };
                outcome.AppliedChanges.Add($"{change.TargetKey}: {Shorten(row.ValueString)} → {Shorten(newValue)}");
                row.ValueString = newValue;
                row.LastUpdated = DateTime.UtcNow;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            try { runtimePolicy.Reload(); }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Configuration repair {FindingKey} was committed but the runtime policy snapshot could not be reloaded; restart LocalGPT to load it.", finding.Key);
            }
            logger.LogInformation("Applied approved configuration repair {FindingKey}/{OptionKey}: {Changes}.",
                finding.Key, option.Key, string.Join("; ", outcome.AppliedChanges));
            outcome.Status = ConfigurationRepairOutcome.Applied;
            outcome.Message = $"Applied \"{option.Label}\".";
            return outcome;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Configuration repair {FindingKey} was canceled before commit.", finding?.Key);
            else
                logger.LogError(exception, "Configuration repair {FindingKey}/{OptionKey} failed; the transaction was not committed.", finding?.Key, option?.Key);
            throw;
        }
    }

    /// <summary>Adds one item to a runtime collection stored as a JSON string array (no duplicate).</summary>
    /// <param name="storedJson">Stored JSON array.</param>
    /// <param name="item">Item to add.</param>
    /// <returns>The updated JSON array.</returns>
    private string AddCollectionItem(string storedJson, string item)
    {
        try
        {
            var values = JsonSerializer.Deserialize<List<string>>(storedJson) ?? [];
            if (!values.Contains(item, StringComparer.OrdinalIgnoreCase))
                values.Add(item);
            return JsonSerializer.Serialize(values);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not add an item to a runtime collection; the stored value is not a JSON string array.");
            throw;
        }
    }

    /// <summary>Shortens a value for the change log.</summary>
    /// <param name="value">Value to shorten.</param>
    /// <returns>At most 120 characters.</returns>
    private string Shorten(string value)
    {
        try
        {
            return value.Length <= 120 ? value : value[..117] + "...";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not shorten a configuration value for the change log.");
            throw;
        }
    }
}
