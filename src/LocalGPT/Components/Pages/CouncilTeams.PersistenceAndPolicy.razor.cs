using System.Net.Http;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.JSInterop;
using static Microsoft.AspNetCore.Components.Web.RenderMode;
using LocalGPT;
using LocalGPT.Components;
using LocalGPT.Components.Layout;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using DevExpress.Blazor;
using DevExpress.Blazor.Office;
using DevExpress.Blazor.RichEdit;
using DevExpress.Blazor.PivotTable;
using LocalGPT.Interfaces;
using Microsoft.Extensions.Options;
using DevExpress.AIIntegration.Blazor.Chat;
using Microsoft.Extensions.AI;
using Markdig;
using System.Dynamic;
using System.Globalization;
using LocalGPT.Components.Shared;
using Microsoft.AspNetCore.Components;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LocalGPT.Components.Pages
{
    /// <summary>
    /// Renders the council teams Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
    /// </summary>
    public partial class CouncilTeams
    {
    /// <summary>
    /// Performs save for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task SaveAsync()
    {
        if (_busy) return;
        if (!_confirmed || _reviewedDefinition != ReviewSnapshot())
        {
            _confirmed = false;
            _status = "Review the current team and check the confirmation box before saving.";
            _hasError = true;
            Notifier.ShowWarning(nameof(CouncilTeams), _status, "Review required");
            return;
        }

        _busy = true;
        try
        {
            NormalizeEditorOrdering();
            _editor.PreferredCapabilities = Deserialize<List<string>>(_capabilitiesJson);
            _editor.AllowedAutomaticFunctions = Deserialize<List<string>>(_allowedFunctionsJson);
            _editor.ArchitectureContracts = Deserialize<List<string>>(_contractsJson);
            RefreshAdvancedJson();
            var saved = await TeamConfigurations.SaveAsync(new SaveCouncilTeamConfigurationRequest
            {
                Team = Clone(_editor),
                IsEnabled = _editor.IsEnabled,
                UserConfirmed = _confirmed
            }).ConfigureAwait(false);
            await InvokeAsync(() =>
            {
                _selectedKey = saved.Key;
                _status = $"Saved '{saved.DisplayName}' with {saved.Roles.Count} role(s) and {CalculateExpandedRoundCount(saved.WorkflowSteps)} maximum expanded round(s).";
                _hasError = false;
                Notifier.ShowSuccess(nameof(CouncilTeams), _status, "Council team saved");
                _confirmed = false;
            }).ConfigureAwait(false);
            await ReloadAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or ArgumentException or InvalidOperationException)
        {
            Logger.LogWarning(ex, "AI Council team configuration was rejected.");
            ComponentActivity.RecordFailure(nameof(CouncilTeams), nameof(SaveAsync), ex);
            await InvokeAsync(() =>
            {
                _status = ex.Message;
                _hasError = true;
                Notifier.ShowError(nameof(CouncilTeams), ex.Message, "Council team rejected");
            }).ConfigureAwait(false);
        }
        finally
        {
            await InvokeAsync(() => _busy = false).ConfigureAwait(false);
        }
    }


    /// <summary>
    /// Deletes selected for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task DeleteSelectedAsync()
    {
        if (!_confirmed)
        {
            _status = "Review the destructive action and check the confirmation box before deleting this preset.";
            _hasError = true;
            return;
        }
        if (string.IsNullOrWhiteSpace(_selectedKey))
            return;
        _busy = true;
        try
        {
            var deletedKey = _selectedKey;
            await TeamConfigurations.DeleteAsync(deletedKey, true).ConfigureAwait(false);
            await InvokeAsync(() =>
            {
                _status = $"Deleted configured Council preset '{deletedKey}'. Its tombstone remains available for template reset.";
                _hasError = false;
                _confirmed = false;
            }).ConfigureAwait(false);
            await ReloadAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Deleting Council team {TeamKey} from the editor failed.", _selectedKey);
            await InvokeAsync(() =>
            {
                _status = ex.Message;
                _hasError = true;
            }).ConfigureAwait(false);
        }
        finally
        {
            await InvokeAsync(() => _busy = false).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Performs reset selected from template for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task ResetSelectedFromTemplateAsync()
    {
        if (!_confirmed)
        {
            _status = "Review the reset and check the confirmation box before replacing this preset from a supplied template.";
            _hasError = true;
            return;
        }
        if (string.IsNullOrWhiteSpace(_selectedKey) || string.IsNullOrWhiteSpace(_resetTemplateKey))
            return;
        _busy = true;
        try
        {
            var templateKey = _resetTemplateKey;
            var reset = await TeamConfigurations.ResetToTemplateAsync(_selectedKey, templateKey, true).ConfigureAwait(false);
            await InvokeAsync(() =>
            {
                _selectedKey = reset.Key;
                _status = $"Reset '{reset.Key}' from supplied template '{templateKey}'.";
                _hasError = false;
                _confirmed = false;
            }).ConfigureAwait(false);
            await ReloadAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Resetting Council team {TeamKey} from template {TemplateKey} failed in the editor.", _selectedKey, _resetTemplateKey);
            await InvokeAsync(() =>
            {
                _status = ex.Message;
                _hasError = true;
            }).ConfigureAwait(false);
        }
        finally
        {
            await InvokeAsync(() => _busy = false).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Performs toggle team automatic function for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="functionName">Function name value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="args">Args value supplied to the council teams operation and used when producing its result.</param>
    private void ToggleTeamAutomaticFunction(string functionName, ChangeEventArgs args)
    {
        try
        {
        _editor.AllowedAutomaticFunctions ??= [];
        var enabled = args.Value is bool value && value;
        _editor.AllowedAutomaticFunctions.RemoveAll(item => string.Equals(item, functionName, StringComparison.OrdinalIgnoreCase));
        if (enabled)
            _editor.AllowedAutomaticFunctions.Add(functionName);
        _editor.AllowedAutomaticFunctions = _editor.AllowedAutomaticFunctions
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _allowedFunctionsJson = Serialize(_editor.AllowedAutomaticFunctions);
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.ToggleTeamAutomaticFunction failed.");
            throw;
        }
    }

    /// <summary>
    /// Sets automatic function policy for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="args">Args value supplied to the council teams operation and used when producing its result.</param>
    private void SetAutomaticFunctionPolicy(CouncilWorkflowStepDefinition step, ChangeEventArgs args)
    {
        try
        {
        ArgumentNullException.ThrowIfNull(step);
        if (!Enum.TryParse<CouncilAutomaticFunctionPolicyMode>(args.Value?.ToString(), ignoreCase: true, out var policy) ||
            policy == CouncilAutomaticFunctionPolicyMode.Legacy)
        {
            policy = CouncilAutomaticFunctionPolicyMode.Disabled;
        }
        step.AutomaticFunctionPolicyMode = policy;
        step.CanUseOrganicFunctions = policy != CouncilAutomaticFunctionPolicyMode.Disabled;
        step.UseBuiltInBehavior = false;
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.SetAutomaticFunctionPolicy failed.");
            throw;
        }
    }

    /// <summary>
    /// Sets step automatic functions for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="args">Args value supplied to the council teams operation and used when producing its result.</param>
    private void SetStepAutomaticFunctions(CouncilWorkflowStepDefinition step, ChangeEventArgs args)
    {
        try
        {
        step.AllowedAutomaticFunctions = CouncilText.ParseUserEditableNameList(args.Value?.ToString());
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.SetStepAutomaticFunctions failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs review confirmation changed for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void ReviewConfirmationChanged()
    {
        try
        {
        _reviewedDefinition = _confirmed ? ReviewSnapshot() : null;
        _status = _confirmed
            ? $"Review confirmed for {_editor.DisplayName} ({_editor.Key})."
            : "Review confirmation cleared.";
        _hasError = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.ReviewConfirmationChanged failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs toggle preferred capability for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="functionName">Function name value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="args">Args value supplied to the council teams operation and used when producing its result.</param>
    private void TogglePreferredCapability(string functionName, ChangeEventArgs args)
    {
        try
        {
        _editor.PreferredCapabilities ??= [];
        var enabled = args.Value is bool value && value;
        _editor.PreferredCapabilities.RemoveAll(item => string.Equals(item, functionName, StringComparison.OrdinalIgnoreCase));
        if (enabled)
            _editor.PreferredCapabilities.Add(functionName);
        _editor.PreferredCapabilities = _editor.PreferredCapabilities
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _capabilitiesJson = Serialize(_editor.PreferredCapabilities);
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.TogglePreferredCapability failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs function namespace for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="entry">Entry value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string FunctionNamespace(DxAiFunctionCatalogEntry entry)
    {
        try
        {
        var name = entry.FunctionName?.Trim() ?? string.Empty;
        var separator = name.LastIndexOf('.');
        return separator > 0 ? name[..separator] : entry.Kind;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.FunctionNamespace failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs toggle role model for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="roleIndex">Role index value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="selectionKey">Selection key value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="args">Args value supplied to the council teams operation and used when producing its result.</param>
    private void ToggleRoleModel(int roleIndex, string selectionKey, ChangeEventArgs args)
    {
        try
        {
        if (roleIndex < 0 || roleIndex >= _editor.Roles.Count)
            return;
        var role = _editor.Roles[roleIndex];
        role.AssignedModelKeys ??= [];
        var enabled = args.Value is bool value && value;
        role.AssignedModelKeys.RemoveAll(item => string.Equals(item, selectionKey, StringComparison.OrdinalIgnoreCase));
        if (enabled)
            role.AssignedModelKeys.Add(selectionKey);
        role.AssignedModelKeys = role.AssignedModelKeys
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.ToggleRoleModel failed.");
            throw;
        }
    }

    /// <summary>Presentation-only model choice. The provider-qualified identity remains the persisted selection key.</summary>
    public sealed record CouncilRoleModelOption(string SelectionKey, string DisplayName);

    private IReadOnlyList<CouncilRoleModelOption> ProviderModelOptions(IEnumerable<MultiModelCouncilModelCandidate> candidates)
    {
        try
        {
            return candidates.OrderBy(candidate => candidate.ModelName, StringComparer.OrdinalIgnoreCase)
            .Select(candidate => new CouncilRoleModelOption(candidate.SelectionKey,
                $"{candidate.ModelName} ({(candidate.IsInstalled ? "reachable" : candidate.IsConfigured ? "configured" : "discovered")})"))
            .ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.ProviderModelOptions failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<string> SelectedProviderModelKeys(
        OrganicCouncilRoleDefinition role, IEnumerable<MultiModelCouncilModelCandidate> candidates)
    {
        try
        {
            var keys = candidates.Select(candidate => candidate.SelectionKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return role.AssignedModelKeys.Where(keys.Contains).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.SelectedProviderModelKeys failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Update only the selected provider group; keep saved identities from other providers and unavailable models.</summary>
    private void SetProviderRoleModels(int roleIndex, IReadOnlyList<string> hostKeys, IEnumerable<string> selectedKeys)
    {
        try
        {
            if (roleIndex < 0 || roleIndex >= _editor.Roles.Count) return;
            var role = _editor.Roles[roleIndex];
            var eligible = hostKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var otherHosts = role.AssignedModelKeys.Where(key => !eligible.Contains(key));
            role.AssignedModelKeys = otherHosts.Concat(selectedKeys.Where(eligible.Contains))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToList();
            _confirmed = false;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.SetProviderRoleModels failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Sets a provider-bound role to an exact invocation count without removing the more general minimum/maximum range controls.</summary>
    /// <param name="roleIndex">Zero-based index of the role being edited.</param>
    /// <param name="args">Change event containing the requested positive invocation count.</param>
    private void SetExactRoleInvocationCount(int roleIndex, ChangeEventArgs args)
    {
        try
        {
        if (!int.TryParse(args.Value?.ToString(), out var count))
            return;
        SetExactRoleInvocationCount(roleIndex, count);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.SetExactRoleInvocationCount failed.");
            throw;
        }
    }

    /// <summary>Sets or clears the optional exact provider-bound role invocation count from the DevExpress number editor.</summary>
    /// <param name="roleIndex">Zero-based index of the role being edited.</param>
    /// <param name="count">Positive fixed invocation count, or null when the editor is left unspecified.</param>
    private void SetExactRoleInvocationCount(int roleIndex, int? count)
    {
        try
        {
        if (roleIndex < 0 || roleIndex >= _editor.Roles.Count || count is null || count < 1)
            return;

        var role = _editor.Roles[roleIndex];
        role.MinimumAiParticipants = count.Value;
        role.MaximumAiParticipants = count.Value;
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.SetExactRoleInvocationCount failed.");
            throw;
        }
    }

    /// <summary>
    /// Removes role model for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="roleIndex">Role index value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="selectionKey">Selection key value supplied to the council teams operation and used when producing its result.</param>
    private void RemoveRoleModel(int roleIndex, string selectionKey)
    {
        try
        {
        if (roleIndex < 0 || roleIndex >= _editor.Roles.Count)
            return;
        var role = _editor.Roles[roleIndex];
        role.AssignedModelKeys ??= [];
        role.AssignedModelKeys.RemoveAll(item => string.Equals(item, selectionKey, StringComparison.OrdinalIgnoreCase));
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RemoveRoleModel failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs unavailable role model keys for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<string> UnavailableRoleModelKeys(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.AssignedModelKeys
            .Where(selectionKey => !IsWorkflowModelAvailable(selectionKey))
            .OrderBy(selectionKey => selectionKey, StringComparer.OrdinalIgnoreCase)
            .ToList();
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.UnavailableRoleModelKeys failed.");
            throw;
        }
    }

    /// <summary>Reconciles persisted provider-qualified model keys to the current unique provider/host identity without guessing across models or hosts.</summary>
    /// <returns>The number of saved bindings migrated in the editor state.</returns>
    private int ReconcileEditorProviderModelBindings()
    {
        try
        {
        var migrated = 0;
        foreach (var role in _editor.Roles)
        {
            role.AssignedModelKeys ??= [];
            role.AssignedModelKeys = role.AssignedModelKeys
                .Select(value => ReconcileProviderModelKey(value, ref migrated))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        foreach (var step in _editor.WorkflowSteps)
        {
            step.AssignedModelName = ReconcileProviderModelKey(step.AssignedModelName, ref migrated);
            step.RoleResultSynthesisModelName = ReconcileProviderModelKey(step.RoleResultSynthesisModelName, ref migrated);
            step.XChildModelName = ReconcileProviderModelKey(step.XChildModelName, ref migrated);
        }

        return migrated;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.ReconcileEditorProviderModelBindings failed.");
            throw;
        }
    }

    /// <summary>Returns the current provider selection key when one saved value has exactly one safe equivalent candidate.</summary>
    /// <param name="savedKey">Persisted selection key or legacy bare model name.</param>
    /// <param name="migrated">Counter incremented only when the stored spelling changes.</param>
    /// <returns>The current unique key, or the untouched saved key when no safe unique match exists.</returns>
    private string ReconcileProviderModelKey(string? savedKey, ref int migrated)
    {
        try
        {
        if (string.IsNullOrWhiteSpace(savedKey))
            return string.Empty;

        var normalized = savedKey.Trim();
        var resolved = new ProviderModelIdentity().ResolveEquivalentCandidate(normalized, _providerModels, out _);
        if (resolved is null)
            return normalized;

        if (!string.Equals(resolved.SelectionKey, normalized, StringComparison.OrdinalIgnoreCase))
            migrated++;
        return resolved.SelectionKey;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.ReconcileProviderModelKey failed.");
            throw;
        }
    }

    /// <summary>Returns whether a role uses an exact provider-qualified model pool.</summary>
    /// <param name="role">Role whose AI assignment policy is inspected.</param>
    /// <returns><see langword="true"/> when the role binds exact provider model identities.</returns>
    private bool UsesProviderBoundRolePool(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.AiSelectionMode is CouncilRoleAiSelectionMode.AssignedModels or CouncilRoleAiSelectionMode.AssignedModelsRandomRange;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.UsesProviderBoundRolePool failed.");
            throw;
        }
    }

    /// <summary>Returns whether a role exposes the configurable minimum/maximum participant-count controls.</summary>
    /// <param name="role">Role whose AI assignment policy is inspected.</param>
    /// <returns><see langword="true"/> for unrestricted random selection or provider-pool random selection.</returns>
    private bool UsesRandomParticipantCount(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.AiSelectionMode is CouncilRoleAiSelectionMode.RandomRange or CouncilRoleAiSelectionMode.AssignedModelsRandomRange or CouncilRoleAiSelectionMode.NeuralRankedRange;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.UsesRandomParticipantCount failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs workflow model candidates for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<MultiModelCouncilModelCandidate> WorkflowModelCandidates(CouncilWorkflowStepDefinition step)
    {
        try
        {
        var role = FindRolePolicy(step.Role);
        IEnumerable<MultiModelCouncilModelCandidate> candidates = _providerModels;
        if (role is not null && UsesProviderBoundRolePool(role) && role.AssignedModelKeys.Count > 0)
        {
            candidates = candidates.Where(candidate =>
                role.AssignedModelKeys.Contains(candidate.SelectionKey, StringComparer.OrdinalIgnoreCase));
        }

        return candidates
            .OrderBy(candidate => candidate.Provider, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.Endpoint, StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.ModelName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.WorkflowModelCandidates failed.");
            throw;
        }
    }

    /// <summary>
    /// Determines whether workflow model available for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="selectionKey">Selection key value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsWorkflowModelAvailable(string selectionKey)
    {
        try
        {
        if (string.IsNullOrWhiteSpace(selectionKey))
            return false;
        return new ProviderModelIdentity().ResolveEquivalentCandidate(selectionKey, _providerModels, out _) is not null;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.IsWorkflowModelAvailable failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs toggle runtime class for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="roleIndex">Role index value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="key">Key value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="args">Args value supplied to the council teams operation and used when producing its result.</param>
    private void ToggleRuntimeClass(int roleIndex, string key, ChangeEventArgs args)
    {
        try
        {
        if (roleIndex < 0 || roleIndex >= _editor.Roles.Count)
            return;
        var role = _editor.Roles[roleIndex];
        role.RuntimeClassKeys ??= [];
        var enabled = args.Value is bool value && value;
        role.RuntimeClassKeys.RemoveAll(item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));
        if (enabled)
            role.RuntimeClassKeys.Add(key);
        role.RuntimeClassKeys = role.RuntimeClassKeys
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.ToggleRuntimeClass failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs runtime classes for for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<CouncilRuntimeClassDefinition> RuntimeClassesFor(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return _runtimeClasses
            .Where(item => role.RuntimeClassKeys.Contains(item.Key, StringComparer.OrdinalIgnoreCase))
            .OrderBy(item => item.Namespace, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RuntimeClassesFor failed.");
            throw;
        }
    }

    /// <summary>
    /// Finds role policy for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="roleName">Role name value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The organic council role definition produced by the operation.</returns>
    private OrganicCouncilRoleDefinition? FindRolePolicy(string? roleName)
    {
        try
        {
            return _editor.Roles.FirstOrDefault(role =>
            !string.IsNullOrWhiteSpace(roleName) &&
            string.Equals(role.Role, roleName.Trim(), StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.FindRolePolicy failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs workflow role policy label for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="roleName">Role name value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="usesDefaultWorkflow">Whether LocalGPT assigns roles through its built-in orchestration.</param>
    /// <returns>The string produced by the operation.</returns>
    private string WorkflowRolePolicyLabel(string? roleName, bool usesDefaultWorkflow)
    {
        try
        {
        var role = FindRolePolicy(roleName);
        return role is null
            ? usesDefaultWorkflow ? "role assigned by LocalGPT default orchestration" : "missing role policy; run will be blocked"
            : $"{RoleAiBadge(role)}; {RoleHumanBadge(role)}";
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.WorkflowRolePolicyLabel failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role AI badge for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RoleAiBadge(OrganicCouncilRoleDefinition role)
    {
        try
        {
        if (role.HumanParticipationMode == HumanParticipationMode.HumanOnly)
            return "Human only · 0 AI";
        if (role.AiSelectionMode == CouncilRoleAiSelectionMode.AllSelected)
            return "All selected AIs";
        if (role.AiSelectionMode == CouncilRoleAiSelectionMode.AssignedModels)
            return $"{role.AssignedModelKeys.Count} provider-bound AI" + (role.AssignedModelKeys.Count == 1 ? string.Empty : "s");
        if (role.AiSelectionMode == CouncilRoleAiSelectionMode.AssignedModelsRandomRange)
        {
            var countText = role.MinimumAiParticipants == role.MaximumAiParticipants
                ? role.MinimumAiParticipants.ToString()
                : $"{role.MinimumAiParticipants}–{role.MaximumAiParticipants}";
            return $"Random {countText} invocation(s) from {role.AssignedModelKeys.Count} provider-bound sage/model(s)";
        }
        if (role.AiSelectionMode == CouncilRoleAiSelectionMode.NeuralRankedRange)
            return "Qualified NUTS ranking with deterministic fallback";
        return role.MinimumAiParticipants == role.MaximumAiParticipants
            ? $"Random {role.MinimumAiParticipants} AI" + (role.MinimumAiParticipants == 1 ? string.Empty : "s")
            : $"Random {role.MinimumAiParticipants}–{role.MaximumAiParticipants} AIs";
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RoleAiBadge failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role human badge for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RoleHumanBadge(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.HumanParticipationMode switch
    {
        HumanParticipationMode.Optional => "Human optional",
        HumanParticipationMode.Required => "Human required",
        HumanParticipationMode.HumanOnly => "Human only",
        _ => "AI role"
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RoleHumanBadge failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role human badge class for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RoleHumanBadgeClass(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.HumanParticipationMode switch
    {
        HumanParticipationMode.Optional => "human-optional",
        HumanParticipationMode.Required => "human-required",
        HumanParticipationMode.HumanOnly => "human-only",
        _ => "human-none"
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RoleHumanBadgeClass failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role performance badge for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RolePerformanceBadge(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.PerformanceMode switch
    {
        CouncilRolePerformanceMode.ImprovisationPlayer => "Improvisation player",
        _ => "Task specialist"
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RolePerformanceBadge failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role boundary badge for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RoleBoundaryBadge(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.BoundaryMode switch
    {
        CouncilRoleBoundaryMode.Collaborative => "Collaborative boundary",
        CouncilRoleBoundaryMode.Strict => "Strict boundary",
        _ => "Bounded role"
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RoleBoundaryBadge failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role language badge for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RoleLanguageBadge(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.LanguageMode switch
    {
        CouncilRoleLanguageMode.SenderLanguage => "Sender language",
        CouncilRoleLanguageMode.English => "English",
        _ => "Model language"
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RoleLanguageBadge failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role policy explanation for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RolePolicyExplanation(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.HumanParticipationMode switch
    {
        HumanParticipationMode.HumanOnly => "This role pauses for a human response and assigns no AI model.",
        HumanParticipationMode.Required => $"The role pauses for a human response, then {RoleAiBadge(role).ToLowerInvariant()} continue with that response in the transcript.",
        HumanParticipationMode.Optional => $"The human may join this role without blocking it; {RoleAiBadge(role).ToLowerInvariant()} are assigned when the round runs.",
        _ => $"No human response is requested for this role; {RoleAiBadge(role).ToLowerInvariant()} are assigned when the round runs."
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RolePolicyExplanation failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role performance explanation for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RolePerformanceExplanation(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.PerformanceMode switch
    {
        CouncilRolePerformanceMode.ImprovisationPlayer => "The AI kernel plays this role as a self-aware improvisation participant, stays inside the fictional scene, and does not seize another role.",
        _ => "The AI kernel approaches this role as a bounded task specialist."
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RolePerformanceExplanation failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role boundary explanation for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RoleBoundaryExplanation(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.BoundaryMode switch
    {
        CouncilRoleBoundaryMode.Collaborative => "The participant may offer clearly labeled suggestions to neighboring roles but may not perform their decisions.",
        CouncilRoleBoundaryMode.Strict => "The participant may speak and act only for this role; narration, rulings, commands and outcomes belonging to another role are forbidden.",
        _ => "The participant remains inside this role and may reference other roles without deciding their actions or outcomes."
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RoleBoundaryExplanation failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role language explanation for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RoleLanguageExplanation(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.LanguageMode switch
    {
        CouncilRoleLanguageMode.SenderLanguage => "Visible output and exposed thinking should follow the latest human sender's language when the model can do so.",
        CouncilRoleLanguageMode.English => "Visible output and exposed thinking are requested in English.",
        _ => "The model may choose the most suitable response language."
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RoleLanguageExplanation failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role coordination explanation for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RoleCoordinationExplanation(OrganicCouncilRoleDefinition role)
    {
        try
        {
        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(role.DistinctAiAssignmentGroup))
            details.Add($"models are kept distinct from other roles in group '{role.DistinctAiAssignmentGroup}'");
        if (!string.IsNullOrWhiteSpace(role.MatchAiParticipantCountToRole))
            details.Add($"AI count follows role '{role.MatchAiParticipantCountToRole}'");
        if (!string.IsNullOrWhiteSpace(role.PairedRole))
        {
            details.Add($"members pair one-to-one with role '{role.PairedRole}'");
            var pairedRole = FindRolePolicy(role.PairedRole);
            if (pairedRole is not null &&
                !string.IsNullOrWhiteSpace(role.DistinctAiAssignmentGroup) &&
                string.Equals(pairedRole.DistinctAiAssignmentGroup, role.DistinctAiAssignmentGroup, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(pairedRole.MatchAiParticipantCountToRole, role.Role, StringComparison.OrdinalIgnoreCase))
            {
                details.Add("one distinct model slot is reserved for each paired member");
            }
        }
        return CouncilText.BuildRoleCoordinationExplanation(details, Logger);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.RoleCoordinationExplanation failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs workflow loop label for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string WorkflowLoopLabel(CouncilWorkflowStepDefinition step)
    {
        try
        {
            return string.IsNullOrWhiteSpace(step.LoopGroup)
            ? "single pass"
            : $"loop {step.LoopGroup}, max {Math.Max(1, step.MaximumLoopIterations)}" +
              (string.IsNullOrWhiteSpace(step.LoopCompletionMarker) ? string.Empty : $", marker {step.LoopCompletionMarker}");
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.WorkflowLoopLabel failed.");
            throw;
        }
    }

    /// <summary>
    /// Calculates expanded round count for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="steps">Council workflow step definition dependency used by the council teams workflow to provide the corresponding application capability.</param>
    /// <returns>The int produced by the operation.</returns>
    private int CalculateExpandedRoundCount(IReadOnlyList<CouncilWorkflowStepDefinition> steps)
    {
        try
        {
        var ordered = steps
            .Where(step => step.IsEnabled)
            .OrderBy(step => step.SortOrder)
            .ThenBy(step => step.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var total = 0;
        for (var index = 0; index < ordered.Count;)
        {
            var step = ordered[index];
            if (string.IsNullOrWhiteSpace(step.LoopGroup))
            {
                total += Math.Max(1, step.RepeatCount);
                index++;
                continue;
            }

            var loopGroup = step.LoopGroup;
            var blockRounds = 0;
            var maximumIterations = 1;
            while (index < ordered.Count && string.Equals(ordered[index].LoopGroup, loopGroup, StringComparison.OrdinalIgnoreCase))
            {
                blockRounds += Math.Max(1, ordered[index].RepeatCount);
                maximumIterations = Math.Max(maximumIterations, Math.Max(1, ordered[index].MaximumLoopIterations));
                index++;
            }
            total += blockRounds * maximumIterations;
        }
        return total;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.CalculateExpandedRoundCount failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs workflow label for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="team">Team value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string WorkflowLabel(OrganicCouncilTeamDefinition team)
    {
        try
        {
            return UsesDefaultWorkflow(team) ? "LocalGPT default orchestration" : "literal custom workflow";
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.WorkflowLabel failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs uses default workflow for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="team">Team value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool UsesDefaultWorkflow(OrganicCouncilTeamDefinition team)
    {
        try
        {
        if (!team.IsSystemSeed || team.IsUserModified)
            return false;
        var expected = new Dictionary<string, (int SortOrder, string ExecutionMode)>(StringComparer.OrdinalIgnoreCase)
        {
            ["member-readiness-introduction"] = (5, "AllMembersParallel"),
            ["expert-preparation"] = (10, "LeaderSingle"),
            ["leader-synthesis"] = (20, "LeaderSingle"),
            ["member-proposals"] = (30, "AllMembersParallel"),
            ["peer-review"] = (40, "AllMembersParallel"),
            ["consensus"] = (50, "LeaderSingle")
        };
        var enabled = team.WorkflowSteps.Where(step => step.IsEnabled).ToList();
        return enabled.Count == expected.Count && enabled.All(step =>
            step.UseBuiltInBehavior &&
            step.RepeatCount == 1 &&
            expected.TryGetValue(step.Key, out var contract) &&
            step.SortOrder == contract.SortOrder &&
            string.Equals(step.ExecutionMode, contract.ExecutionMode, StringComparison.OrdinalIgnoreCase));
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.UsesDefaultWorkflow failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs clone for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The organic council team definition produced by the operation.</returns>
    private OrganicCouncilTeamDefinition Clone(OrganicCouncilTeamDefinition value)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<OrganicCouncilTeamDefinition>(Serialize(value), JsonOptions) ?? new();
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.PersistenceAndPolicy.Clone failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs serialize for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <typeparam name="T">Type used for t values handled by <see cref="CouncilTeams"/>.</typeparam>
    /// <param name="value">Value value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string Serialize<T>(T value)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Serialize(value, JsonOptions);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.Serialize failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs deserialize for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <typeparam name="T">Type used for t values handled by <see cref="CouncilTeams"/>.</typeparam>
    /// <param name="json">Json value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The t produced by the operation.</returns>
    private T Deserialize<T>(string json)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<T>(json, JsonOptions) ?? throw new System.Text.Json.JsonException("The JSON value is empty.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.Deserialize failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    
    }
}
