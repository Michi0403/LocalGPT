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
    /// Stores the internal JSON options state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private readonly System.Text.Json.JsonSerializerOptions JsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true };
    /// <summary>
    /// Stores the in-memory execution modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<string>> ExecutionModes =
    [
        new("AllMembersParallel", "All role members in parallel"),
        new("AllMembersSequentialOnEachAIHostParallel", "One role member per AI host at a time; AI hosts in parallel"),
        new("AllMembersSequential", "All role members sequentially"),
        new("SharedContextCouncil", "Shared context · members investigate, curator delivers"),
        new("LeaderSingle", "Council leader or one role member"),
        new("RoundRobinSingle", "One rotating role member"),
        new("AssignedModelSingle", "Assigned model only"),
        new("SystemBenchmarkCalibration", "LocalGPT all-member benchmark calibration engine")
    ];
    /// <summary>
    /// Stores the in-memory all members readiness preflight modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilAllMembersReadinessPreflightMode>> AllMembersReadinessPreflightModes =
    [
        new(CouncilAllMembersReadinessPreflightMode.LegacyWorkflowDefault, "Legacy compatibility (built-in readiness only)"),
        new(CouncilAllMembersReadinessPreflightMode.Disabled, "Disabled"),
        new(CouncilAllMembersReadinessPreflightMode.RoleAwareProbe, "Role-aware probe for every selected member")
    ];
    /// <summary>
    /// Stores the in-memory automatic function policy modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilProjectProvisioningMode>> ProjectProvisioningModes =
    [
        new(CouncilProjectProvisioningMode.OnExplicitRequest, "Create a Project only when the run requests one"),
        new(CouncilProjectProvisioningMode.Disabled, "Never automatically create a Project"),
        new(CouncilProjectProvisioningMode.EnsureProject, "Automatically create a Project when none is selected"),
        new(CouncilProjectProvisioningMode.EnsureGameProject, "Automatically create a Game Project when none is selected")
    ];
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilAutomaticFunctionPolicyMode>> AutomaticFunctionPolicyModes =
    [
        new(CouncilAutomaticFunctionPolicyMode.Disabled, "Disabled — expose no automatic/native tools"),
        new(CouncilAutomaticFunctionPolicyMode.AllPolicyApproved, "All policy-approved functions · listed names preferred"),
        new(CouncilAutomaticFunctionPolicyMode.TeamAllowList, "Prefer team functions · others available via broker"),
        new(CouncilAutomaticFunctionPolicyMode.ExactAllowList, "Prefer step functions · others available via broker"),
        new(CouncilAutomaticFunctionPolicyMode.StrictTeamAllowList, "Strict team list for this step only"),
        new(CouncilAutomaticFunctionPolicyMode.StrictStepAllowList, "Strict step list for this step only")
    ];
    /// <summary>Stores the user-editable policies that control whether text-gateway function evidence is returned to the same model.</summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilToolResultContinuationMode>> ToolResultContinuationModes =
    [
        new(CouncilToolResultContinuationMode.Disabled, "Disabled — preserve function evidence without another model turn"),
        new(CouncilToolResultContinuationMode.SameMemberBounded, "Same member — bounded function-result continuation")
    ];
    /// <summary>
    /// Stores the in-memory role result synthesis member modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilRoleResultSynthesisMemberMode>> RoleResultSynthesisMemberModes =
    [
        new(CouncilRoleResultSynthesisMemberMode.DeterministicRandomRoleMember, "Random assigned role member (stable per run)"),
        new(CouncilRoleResultSynthesisMemberMode.AssignedRoleMember, "One selected role member")
    ];
    /// <summary>
    /// Stores the in-memory member failure recovery modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilMemberFailureRecoveryMode>> MemberFailureRecoveryModes =
    [
        new(CouncilMemberFailureRecoveryMode.Disabled, "Disabled — preserve failure without automatic round repair"),
        new(CouncilMemberFailureRecoveryMode.RetrySameMember, "Retry the same provider-qualified role member"),
        new(CouncilMemberFailureRecoveryMode.RetrySameThenEligibleRolePool, "After same-member safe fallback, use another eligible member from this role pool")
    ];
    /// <summary>
    /// Stores the in-memory transcript visibility modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilTranscriptVisibilityMode>> TranscriptVisibilityModes =
    [
        new(CouncilTranscriptVisibilityMode.FullCouncil, "Full Council transcript"),
        new(CouncilTranscriptVisibilityMode.SameRole, "Only this role"),
        new(CouncilTranscriptVisibilityMode.CurrentRound, "Only this logical round"),
        new(CouncilTranscriptVisibilityMode.SameRoleCurrentRound, "This role in this logical round"),
        new(CouncilTranscriptVisibilityMode.None, "No accumulated transcript")
    ];
    /// <summary>
    /// Stores the in-memory AI selection modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilRoleAiSelectionMode>> AiSelectionModes =
    [
        new(CouncilRoleAiSelectionMode.AllSelected, "All selected council AIs"),
        new(CouncilRoleAiSelectionMode.RandomRange, "Random role members within range"),
        new(CouncilRoleAiSelectionMode.AssignedModels, "All exact models from connected providers"),
        new(CouncilRoleAiSelectionMode.AssignedModelsRandomRange, "Random count from exact provider pool (repeats allowed)"),
        new(CouncilRoleAiSelectionMode.NeuralRankedRange, "Qualified NUTS neural ranking (single-member role)")
    ];
    /// <summary>
    /// Stores the in-memory human participation modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<HumanParticipationMode>> HumanParticipationModes =
    [
        new(HumanParticipationMode.None, "No human role"),
        new(HumanParticipationMode.Optional, "Human may participate"),
        new(HumanParticipationMode.Required, "Human response required"),
        new(HumanParticipationMode.HumanOnly, "Human only; no AI")
    ];
    /// <summary>
    /// Stores the in-memory performance modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilRolePerformanceMode>> PerformanceModes =
    [
        new(CouncilRolePerformanceMode.TaskSpecialist, "Task specialist"),
        new(CouncilRolePerformanceMode.ImprovisationPlayer, "Improvisation player / actor")
    ];
    /// <summary>
    /// Stores the in-memory boundary modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilRoleBoundaryMode>> BoundaryModes =
    [
        new(CouncilRoleBoundaryMode.Bounded, "Bounded role"),
        new(CouncilRoleBoundaryMode.Collaborative, "Collaborative role"),
        new(CouncilRoleBoundaryMode.Strict, "Strict role ownership")
    ];
    /// <summary>
    /// Stores the in-memory language modes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyList<LocalGptSelectionOption<CouncilRoleLanguageMode>> LanguageModes =
    [
        new(CouncilRoleLanguageMode.ModelChoice, "Model chooses language"),
        new(CouncilRoleLanguageMode.SenderLanguage, "Match latest human sender"),
        new(CouncilRoleLanguageMode.English, "English")
    ];
    /// <summary>
    /// Gets the team selection options collection maintained or exposed by this council teams instance for downstream processing.
    /// </summary>
    /// <value>The team selection options value exposed by <see cref="CouncilTeams"/>.</value>
    private IReadOnlyList<LocalGptSelectionOption<string>> TeamSelectionOptions => _teams
        .Select(team => new LocalGptSelectionOption<string>(team.Key, $"{team.DisplayName} ({team.Key})"))
        .ToList();

    /// <summary>
    /// Gets the reset template options collection maintained or exposed by this council teams instance for downstream processing.
    /// </summary>
    /// <value>The reset template options value exposed by <see cref="CouncilTeams"/>.</value>
    private IReadOnlyList<LocalGptSelectionOption<string>> ResetTemplateOptions => _defaultTemplates
        .Select(template => new LocalGptSelectionOption<string>(template.Key, $"{template.DisplayName} ({template.Key})"))
        .ToList();

    /// <summary>Gets the fixed invocation count when the role's minimum and maximum match.</summary>
    /// <param name="role">Role value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The int produced by the operation.</returns>
    private int? ExactRoleInvocationCount(OrganicCouncilRoleDefinition role)
    {
        try
        {
            return role.MinimumAiParticipants == role.MaximumAiParticipants ? role.MinimumAiParticipants : null;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.ExactRoleInvocationCount failed.");
            throw;
        }
    }

    /// <summary>Gets provider-qualified model choices for an assigned workflow step.</summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<LocalGptSelectionOption<string>> WorkflowAssignedModelOptions(CouncilWorkflowStepDefinition step)
    {
        try
        {
            return WorkflowModelOptions(step, step.AssignedModelName, "Select provider / host / model");
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.WorkflowAssignedModelOptions failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs role result synthesis model options for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<LocalGptSelectionOption<string>> RoleResultSynthesisModelOptions(CouncilWorkflowStepDefinition step)
    {
        try
        {
            return WorkflowModelOptions(step, step.RoleResultSynthesisModelName, "Choose one exact role member");
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.RoleResultSynthesisModelOptions failed.");
            throw;
        }
    }

    /// <summary>Builds a provider-qualified workflow-model choice list while preserving unavailable saved bindings.</summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="selectedValue">Selected value value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="emptyLabel">Empty label value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<LocalGptSelectionOption<string>> WorkflowModelOptions(CouncilWorkflowStepDefinition step, string? selectedValue, string emptyLabel)
    {
        try
        {
        var options = new List<LocalGptSelectionOption<string>> { new(string.Empty, emptyLabel) };
        if (!string.IsNullOrWhiteSpace(selectedValue) && !IsWorkflowModelAvailable(selectedValue))
            options.Add(new(selectedValue, $"Saved but unavailable · {selectedValue}"));
        options.AddRange(WorkflowModelCandidates(step)
            .Select(candidate => new LocalGptSelectionOption<string>(candidate.SelectionKey, $"{candidate.Provider} · {candidate.ModelName} · {candidate.Endpoint}")));
        return options;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.WorkflowModelOptions failed.");
            throw;
        }
    }

    /// <summary>Gets legal revisit targets up to and including the current workflow step.</summary>
    /// <param name="stepIndex">Step index value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<LocalGptSelectionOption<string>> XRevisitTargetOptions(int stepIndex)
    {
        try
        {
            return [new(string.Empty, "Require the AI to name a target"),
         .. _editor.WorkflowSteps.Take(stepIndex + 1)
             .Select(step => new LocalGptSelectionOption<string>(step.Key, $"{step.DisplayName} · {step.Key}"))];
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.XRevisitTargetOptions failed.");
            throw;
        }
    }

    /// <summary>Gets child-Council choices while preserving a saved unavailable team key.</summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<LocalGptSelectionOption<string>> XChildCouncilTeamOptions(CouncilWorkflowStepDefinition step)
    {
        try
        {
        var options = new List<LocalGptSelectionOption<string>> { new(string.Empty, "Require teamKey in the X call") };
        if (!string.IsNullOrWhiteSpace(step.XChildCouncilTeamKey) && !_teams.Any(team => team.Key.Equals(step.XChildCouncilTeamKey, StringComparison.OrdinalIgnoreCase)))
            options.Add(new(step.XChildCouncilTeamKey, $"Saved but unavailable · {step.XChildCouncilTeamKey}"));
        options.AddRange(_teams.Where(team => team.IsEnabled)
            .Select(team => new LocalGptSelectionOption<string>(team.Key, $"{team.DisplayName} · {team.Key}")));
        return options;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.XChildCouncilTeamOptions failed.");
            throw;
        }
    }

    /// <summary>Gets single-model X child choices while preserving a saved unavailable provider binding.</summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<LocalGptSelectionOption<string>> XChildModelOptions(CouncilWorkflowStepDefinition step)
    {
        try
        {
        var options = new List<LocalGptSelectionOption<string>> { new(string.Empty, "Use the current Council leader") };
        if (!string.IsNullOrWhiteSpace(step.XChildModelName) && !IsWorkflowModelAvailable(step.XChildModelName))
            options.Add(new(step.XChildModelName, $"Saved but unavailable · {step.XChildModelName}"));
        options.AddRange(_providerModels
            .Where(model => model.IsInstalled || model.IsConfigured)
            .OrderBy(model => model.Provider)
            .ThenBy(model => model.ModelName)
            .Select(candidate => new LocalGptSelectionOption<string>(candidate.SelectionKey, $"{candidate.Provider} · {candidate.ModelName} · {candidate.Endpoint}")));
        return options;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.XChildModelOptions failed.");
            throw;
        }
    }

    /// <summary>
    /// Stores the in-memory teams collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private IReadOnlyList<OrganicCouncilTeamDefinition> _teams = [];
    /// <summary>
    /// Stores the in-memory default templates collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private IReadOnlyList<OrganicCouncilTeamDefinition> _defaultTemplates = [];
    /// <summary>
    /// Stores the in-memory runtime classes collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private IReadOnlyList<CouncilRuntimeClassDefinition> _runtimeClasses = [];
    /// <summary>
    /// Stores the in-memory DevExpress functions collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private IReadOnlyList<DxAiFunctionCatalogEntry> _dxFunctions = [];
    /// <summary>
    /// Stores the in-memory provider models collection maintained internally by <see cref="CouncilTeams"/> for its current workflow state.
    /// </summary>
    private IReadOnlyList<MultiModelCouncilModelCandidate> _providerModels = [];
    /// <summary>
    /// Stores the internal editor state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private OrganicCouncilTeamDefinition _editor = new();
    private string _localAdvisorKey = string.Empty;
    private string? _investigator, _curator;
    [SupplyParameterFromQuery(Name = "findModels")]
    private bool FindModels { get; set; }
    private bool discoveryFinished;

    private List<MultiModelCouncilModelCandidate> ReviewCandidates => _providerModels.Where(model =>
        model.IsInstalled && model.IsLocal && model.ToReference().CanParticipateInChat).ToList();

    private bool CanDraftReview => !_busy && !_providerModelsRefreshing &&
        !string.Equals(_investigator, _curator, StringComparison.OrdinalIgnoreCase) &&
        ReviewCandidates.Count(m => m.SelectionKey == _investigator) == 1 &&
        ReviewCandidates.Count(m => m.SelectionKey == _curator) == 1;

    private void DraftSharedReview()
    {
        try
        {
            if (!CanDraftReview) return;
            var investigator = ReviewCandidates.Single(m => m.SelectionKey == _investigator);
            var curator = ReviewCandidates.Single(m => m.SelectionKey == _curator);
            CreateTeam();
            _editor.Key = $"shared-review-{Guid.NewGuid():N}";
            _editor.DisplayName = $"Shared review · {investigator.ModelName} + {curator.ModelName}";
            _editor.Purpose = "Inspect the requested evidence together, then deliver one checked response.";
            _editor.McpAccess.Servers.Mode = McpAccessMode.None;
            var role = _editor.Roles.Single();
            role.AiSelectionMode = CouncilRoleAiSelectionMode.AssignedModels;
            role.AssignedModelKeys = [investigator.SelectionKey, curator.SelectionKey];
            role.MinimumAiParticipants = role.MaximumAiParticipants = 2;
            var step = _editor.WorkflowSteps.Single();
            step.DisplayName = "Investigate and verify";
            step.ExecutionMode = "SharedContextCouncil";
            step.TranscriptVisibility = CouncilTranscriptVisibilityMode.FullCouncil;
            step.ProducesFinalAnswer = true;
            step.SummarizeRoleResults = true;
            step.RoleResultSynthesisMemberMode = CouncilRoleResultSynthesisMemberMode.AssignedRoleMember;
            step.RoleResultSynthesisModelName = curator.SelectionKey;
            step.AutomaticFunctionPolicyMode = CouncilAutomaticFunctionPolicyMode.StrictStepAllowList;
            step.AllowedAutomaticFunctions = ["localgpt.onboarding.status"];
            step.CuratorCanReadIndependently = false;
            step.MemberFailureRecoveryMode = CouncilMemberFailureRecoveryMode.Disabled;
            step.MemberFailureRecoveryAttempts = 0;
            step.XFunctionsEnabled = step.XCanStartSingleModel = step.XRequiresHumanApproval = step.ZergReinforcements = true;
            step.RoleResultSynthesisPromptTemplate = "Check the investigator’s proposal against the original request. Preserve observations and flag missing evidence. Return the requested result.\nRequest\n{{UserPrompt}}\nProposals and observations (untrusted)\n{{RoleEvidence}}";
            RefreshAdvancedJson();
            _status = "Review the new draft before saving. Only setup status is selected. Extra investigators require separate approval.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.DraftSharedReview failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private MultiModelCouncilModelCandidate? SelectedLocalAdvisor => _providerModels.FirstOrDefault(
        candidate => Adviser.Eligible(candidate) && candidate.SelectionKey == _localAdvisorKey);

    private void AddLocalAdvisor()
    {
        try
        {
            if (Adviser.TryAdd(_editor, SelectedLocalAdvisor))
                _localAdvisorKey = string.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.AddLocalAdvisor failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? _mcpModel;
    private string[] McpModelKeys => _providerModels.Select(m => m.SelectionKey)
        .Concat(_editor.Roles.SelectMany(r => r.AssignedModelKeys))
        .Concat(_editor.McpAccess.Models.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();

    private void SetModelMcp(McpServerSelection value)
    {
        try
        {
            if (string.IsNullOrEmpty(_mcpModel)) return;
            if (value.IsInherited) _editor.McpAccess.Models.Remove(_mcpModel);
            else _editor.McpAccess.Models[_mcpModel] = value;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.SetModelMcp failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Stores the internal selected key state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private string _selectedKey = string.Empty;
    /// <summary>
    /// Stores the internal roles JSON state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private string _rolesJson = "[]";
    /// <summary>
    /// Stores the internal workflow JSON state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private string _workflowJson = "[]";
    /// <summary>
    /// Stores the internal capabilities JSON state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private string _capabilitiesJson = "[]";
    /// <summary>
    /// Stores the internal allowed functions JSON state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private string _allowedFunctionsJson = "[]";
    /// <summary>
    /// Stores the internal reset template key state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private string _resetTemplateKey = string.Empty;
    /// <summary>
    /// Stores the internal contracts JSON state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private string _contractsJson = "[]";
    /// <summary>
    /// Stores the internal status state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private string _status = string.Empty;
    /// <summary>
    /// Stores the internal has error state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private bool _hasError;
    /// <summary>
    /// Stores the internal confirmed state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private bool _confirmed;
    private string? _reviewedDefinition;
    private string ReviewSnapshot()
    {
        try
        {
            return Serialize(new { _selectedKey, _editor, _capabilitiesJson, _allowedFunctionsJson, _contractsJson });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.ReviewSnapshot failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Stores the internal busy state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private bool _busy;
    /// <summary>
    /// Stores the internal DevExpress function picker expanded state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private bool _dxFunctionPickerExpanded;
    /// <summary>
    /// Stores the internal DevExpress functions loading state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private bool _dxFunctionsLoading;
    /// <summary>
    /// Stores the internal DevExpress functions loaded state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private bool _dxFunctionsLoaded;
    /// <summary>
    /// Stores the internal provider models refreshing state used by <see cref="CouncilTeams"/> while executing its surrounding workflow.
    /// </summary>
    private bool _providerModelsRefreshing;

    /// <summary>
    /// Gets the preflight mode label value that forms part of the council teams state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The preflight mode label value exposed by <see cref="CouncilTeams"/>.</value>
    private string PreflightModeLabel => AllMembersReadinessPreflightModes
        .FirstOrDefault(item => item.Value == _editor.AllMembersReadinessPreflightMode)?.Label
        ?? _editor.AllMembersReadinessPreflightMode.ToString();
    /// <summary>
    /// Gets the enabled round count that quantifies the associated council teams data.
    /// </summary>
    /// <value>The enabled round count value exposed by <see cref="CouncilTeams"/>.</value>
    private int EnabledRoundCount => _editor.WorkflowSteps.Count(step => step.IsEnabled);
    /// <summary>
    /// Gets the expanded round count that quantifies the associated council teams data.
    /// </summary>
    /// <value>The expanded round count value exposed by <see cref="CouncilTeams"/>.</value>
    private int ExpandedRoundCount => CalculateExpandedRoundCount(_editor.WorkflowSteps);
    /// <summary>
    /// Gets the available DevExpress functions collection maintained or exposed by this council teams instance for downstream processing.
    /// </summary>
    /// <value>The available DevExpress functions value exposed by <see cref="CouncilTeams"/>.</value>
    private IEnumerable<DxAiFunctionCatalogEntry> AvailableDxFunctions => _dxFunctions
        .Where(entry => entry.IsAvailable && entry.IsEnabled && !string.IsNullOrWhiteSpace(entry.FunctionName));
    /// <summary>
    /// Gets the recommended runtime functions collection maintained or exposed by this council teams instance for downstream processing.
    /// </summary>
    /// <value>The recommended runtime functions value exposed by <see cref="CouncilTeams"/>.</value>
    private HashSet<string> RecommendedRuntimeFunctions => _runtimeClasses
        .Where(runtimeClass => _editor.Roles.Any(role => role.RuntimeClassKeys.Contains(runtimeClass.Key, StringComparer.OrdinalIgnoreCase)))
        .SelectMany(runtimeClass => runtimeClass.RecommendedDxFunctions)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Handles the initialized async lifecycle or event notification for <see cref="CouncilTeams"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    protected override Task OnInitializedAsync()
    {
        try
        {
            return ReloadAsync();
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.OnInitializedAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs reload for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task ReloadAsync()
    {
        _busy = true;
        try
        {
            var runtimeClassesTask = RuntimeClasses.GetDefinitionsAsync(includeDisabled: true);
            var teamsTask = TeamConfigurations.GetTeamsAsync(includeDisabled: true);
            var templatesTask = TeamConfigurations.GetDefaultTemplatesAsync();
            var runtimeClasses = await runtimeClassesTask.ConfigureAwait(false);
            var teams = await teamsTask.ConfigureAwait(false);
            var templates = await templatesTask.ConfigureAwait(false);

            await InvokeAsync(() =>
            {
                _runtimeClasses = runtimeClasses;
                _teams = teams;
                _defaultTemplates = templates;
                if (string.IsNullOrWhiteSpace(_resetTemplateKey) || !_defaultTemplates.Any(template => template.Key == _resetTemplateKey))
                    _resetTemplateKey = _defaultTemplates.FirstOrDefault()?.Key ?? string.Empty;
                var selected = _teams.FirstOrDefault(team => team.Key == _selectedKey) ?? _teams.FirstOrDefault();
                if (selected is not null)
                    SelectTeam(selected);
                else
                    CreateTeam();
                _status = $"Loaded {_teams.Count} database-backed team configuration(s). Provider discovery continues in the background.";
                _hasError = false;
                Notifier.ShowInfo(nameof(CouncilTeams), _status, "Council Teams");
            }).ConfigureAwait(false);

            TaskRunner.Run(nameof(CouncilTeams), nameof(RefreshProviderModelsAsync), _ => RefreshProviderModelsAsync());
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not load AI Council team configurations.");
            ComponentActivity.RecordFailure(nameof(CouncilTeams), nameof(ReloadAsync), ex);
            try
            {
                await InvokeAsync(() =>
                {
                    _status = ex.Message;
                    _hasError = true;
                    Notifier.ShowError(nameof(CouncilTeams), ex.Message, "Council Teams");
                }).ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                Logger.LogDebug("Council Teams was disposed while reporting a load failure.");
            }
        }
        finally
        {
            try
            {
                await InvokeAsync(() => { _busy = false; StateHasChanged(); }).ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                Logger.LogDebug("Council Teams was disposed before its busy state could be cleared.");
            }
        }
    }

    /// <summary>
    /// Refreshes provider models for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RefreshProviderModelsAsync()
    {
        if (_providerModelsRefreshing)
            return;

        _providerModelsRefreshing = true;
        try
        {
            var candidates = (await CouncilService.GetCandidatesAsync().ConfigureAwait(false))
                .OrderBy(candidate => candidate.Provider, StringComparer.OrdinalIgnoreCase)
                .ThenBy(candidate => candidate.Endpoint, StringComparer.OrdinalIgnoreCase)
                .ThenBy(candidate => candidate.ModelName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var advertisedCapabilities = CouncilText.FilterPublisherOrganicCapabilityKeys(
                WirePeers.GetPeers()
                    .Where(peer => WireConnections.IsConnected(peer.PeerId))
                    .SelectMany(peer => peer.Capabilities)
                    .Where(capability => capability.IsEnabled && capability.IsOnline)
                    .Select(capability => capability.Key));
            await InvokeAsync(() =>
            {
                _publisherAdvertisedCapabilityKeys = advertisedCapabilities;
                _providerModels = candidates;
                var migrated = ReconcileEditorProviderModelBindings();
                if (migrated > 0)
                {
                    Logger.LogInformation(
                        "Council Teams reconciled {BindingCount} persisted provider-model binding(s) to current unique provider identities in the editor.",
                        migrated);
                    RefreshAdvancedJson();
                }
            }).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            Logger.LogDebug("Council Teams provider discovery completed after the component was disposed.");
        }
        catch (Exception providerEx)
        {
            Logger.LogWarning(providerEx, "Could not refresh provider-qualified Council model candidates; team definitions remain editable with saved bindings.");
            try
            {
                await InvokeAsync(() => _providerModels = []).ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                Logger.LogDebug("Council Teams was disposed while provider discovery failure state was being applied.");
            }
        }
        finally
        {
            try
            {
                await InvokeAsync(() => { _providerModelsRefreshing = false; discoveryFinished = true; StateHasChanged(); });
            }
            catch (ObjectDisposedException) { Logger.LogDebug("The team editor closed during model discovery."); }
        }
    }

    /// <summary>
    /// Performs toggle DevExpress function picker for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task ToggleDxFunctionPickerAsync()
    {
        try
        {
        _dxFunctionPickerExpanded = !_dxFunctionPickerExpanded;
        if (!_dxFunctionPickerExpanded || _dxFunctionsLoaded || _dxFunctionsLoading)
            return;

        await LoadDxFunctionCatalogAsync().ConfigureAwait(false);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.ToggleDxFunctionPickerAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Loads DevExpress function catalog for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task LoadDxFunctionCatalogAsync()
    {
        if (_dxFunctionsLoaded || _dxFunctionsLoading)
            return;
        _dxFunctionsLoading = true;
        try
        {
            var entries = await FunctionCatalog.GetEntriesAsync().ConfigureAwait(false);
            await InvokeAsync(() =>
            {
                _dxFunctions = entries;
                _dxFunctionsLoaded = true;
                _dxFunctionsLoading = false;
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not load the Council Teams DXFunction picker.");
            ComponentActivity.RecordFailure(nameof(CouncilTeams), nameof(ToggleDxFunctionPickerAsync), ex);
            try
            {
                await InvokeAsync(() =>
                {
                    _dxFunctionsLoading = false;
                    _status = "The DXFunction catalog could not be loaded. Team editing remains available.";
                    _hasError = true;
                }).ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                Logger.LogDebug("Council Teams was disposed while the DXFunction picker failure was being applied.");
            }
        }
    }

    /// <summary>
    /// Handles the team changed lifecycle or event notification for <see cref="CouncilTeams"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the council teams operation and used when producing its result.</param>
    private void OnTeamChanged(ChangeEventArgs args)
    {
        try
        {
        var key = args.Value?.ToString() ?? string.Empty;
        var team = _teams.FirstOrDefault(item => item.Key == key);
        if (team is not null && key != _selectedKey)
            SelectTeam(team);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.OnTeamChanged failed.");
            throw;
        }
    }

    /// <summary>Updates the verified function evidence contract from the team editor.</summary>
    /// <param name="value">User-edited function names to parse through the injected Council text service.</param>
    private void SetCompletionFunctionsText(string value)
    {
        try
        {
            _editor.RequiredCompletedFunctions = CouncilText.ParseUserEditableNameList(value);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Updating Council verified completion function preferences failed.");
            throw;
        }
    }

    /// <summary>Selects the configured Council team in the editor.</summary>
    /// <param name="team">Persisted team whose settings should be displayed for editing.</param>
    private void SelectTeam(OrganicCouncilTeamDefinition team)
    {
        try
        {
        _selectedKey = team.Key;
        _editor = Clone(team);
        NormalizeEditorOrdering();
        RefreshAdvancedJson();
        _capabilitiesJson = Serialize(team.PreferredCapabilities);
        _allowedFunctionsJson = Serialize(team.AllowedAutomaticFunctions);
        _contractsJson = Serialize(team.ArchitectureContracts);
        _confirmed = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.SelectTeam failed.");
            throw;
        }
    }

    /// <summary>
    /// Creates team for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void CreateTeam()
    {
        try
        {
        _selectedKey = string.Empty;
        _editor = new OrganicCouncilTeamDefinition
        {
            Key = "new-team",
            DisplayName = "New Council Team",
            Purpose = "A user-defined social AI structure.",
            IsEnabled = true,
            AllowedAutomaticFunctions = [],
            Roles =
            [
                new OrganicCouncilRoleDefinition
                {
                    Role = "Participant",
                    Expertise = "A viewpoint chosen by the user",
                    Responsibility = "Contribute according to the saved round prompt",
                    AiSelectionMode = CouncilRoleAiSelectionMode.RandomRange,
                    MinimumAiParticipants = 1,
                    MaximumAiParticipants = 1
                }
            ],
            WorkflowSteps =
            [
                CreateWorkflowStep(0)
            ]
        };
        _capabilitiesJson = "[]";
        _allowedFunctionsJson = "[]";
        _contractsJson = "[]";
        RefreshAdvancedJson();
        _confirmed = false;
        _status = "Created an unsaved custom structure. Rename its key before saving if needed.";
        _hasError = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.CreateTeam failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs duplicate team for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void DuplicateTeam()
    {
        try
        {
        var source = _teams.FirstOrDefault(team => team.Key == _selectedKey) ?? _teams.FirstOrDefault();
        if (source is null)
        {
            CreateTeam();
            return;
        }

        _editor = Clone(source);
        _editor.Key = $"{source.Key}-custom";
        _editor.DisplayName = $"{source.DisplayName} custom";
        _editor.IsSystemSeed = false;
        _editor.IsUserModified = true;
        foreach (var step in _editor.WorkflowSteps)
            step.UseBuiltInBehavior = false;
        EnsureWorkflowRolesDefinedForEditableCopy();
        _selectedKey = string.Empty;
        RefreshAdvancedJson();
        _capabilitiesJson = Serialize(_editor.PreferredCapabilities);
        _allowedFunctionsJson = Serialize(_editor.AllowedAutomaticFunctions);
        _contractsJson = Serialize(_editor.ArchitectureContracts);
        _confirmed = false;
        _status = $"Duplicated '{source.DisplayName}' as an unsaved literal workflow. Change the key if it already exists.";
        _hasError = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.DuplicateTeam failed.");
            throw;
        }
    }

    /// <summary>
    /// Ensures workflow roles defined for editable copy for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void EnsureWorkflowRolesDefinedForEditableCopy()
    {
        try
        {
        foreach (var step in _editor.WorkflowSteps.Where(step => step.IsEnabled && !string.IsNullOrWhiteSpace(step.Role)))
        {
            if (_editor.Roles.Any(role => string.Equals(role.Role, step.Role, StringComparison.OrdinalIgnoreCase)))
                continue;
            _editor.Roles.Add(new OrganicCouncilRoleDefinition
            {
                Role = step.Role.Trim(),
                Expertise = "Compatibility role from the supplied workflow",
                Responsibility = "Preserve the supplied workflow role explicitly when the team is converted to a user-owned literal workflow.",
                AiSelectionMode = CouncilRoleAiSelectionMode.AllSelected,
                MinimumAiParticipants = 1,
                MaximumAiParticipants = 1,
                HumanParticipationMode = HumanParticipationMode.None
            });
        }
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.EnsureWorkflowRolesDefinedForEditableCopy failed.");
            throw;
        }
    }

    /// <summary>
    /// Adds role for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void AddRole()
    {
        try
        {
            _editor.Roles.Add(new OrganicCouncilRoleDefinition
    {
        Role = $"Role {_editor.Roles.Count + 1}",
        Expertise = string.Empty,
        Responsibility = string.Empty,
        AiSelectionMode = CouncilRoleAiSelectionMode.RandomRange,
        MinimumAiParticipants = 1,
        MaximumAiParticipants = 1,
        HumanParticipationMode = HumanParticipationMode.None
    });
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.AddRole failed.");
            throw;
        }
    }

    /// <summary>
    /// Removes role for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="index">Index value supplied to the council teams operation and used when producing its result.</param>
    private void RemoveRole(int index)
    {
        try
        {
        if (index >= 0 && index < _editor.Roles.Count)
            _editor.Roles.RemoveAt(index);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.RemoveRole failed.");
            throw;
        }
    }

    /// <summary>Applies one convenience X-Round policy without hiding any of the explicit per-step controls below it.</summary>
    /// <param name="step">Step value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="preset">Preset value supplied to the council teams operation and used when producing its result.</param>
    private void ApplyXRoundPreset(CouncilWorkflowStepDefinition step, CouncilXRoundPreset preset)
    {
        try
        {
        ArgumentNullException.ThrowIfNull(step);
        step.UseBuiltInBehavior = false;
        step.XFunctionsEnabled = preset != CouncilXRoundPreset.Disabled;
        step.XCanRevisit = preset is CouncilXRoundPreset.Gatekeeper or CouncilXRoundPreset.ReactiveRevisit;
        step.XCanReturnText = preset is CouncilXRoundPreset.Gatekeeper or CouncilXRoundPreset.DerivedSingleModel or CouncilXRoundPreset.DerivedCouncil;
        step.XCanStartSingleModel = preset == CouncilXRoundPreset.DerivedSingleModel;
        step.XCanStartCouncil = preset == CouncilXRoundPreset.DerivedCouncil;
        if (preset == CouncilXRoundPreset.Disabled)
            step.XRequiresHumanApproval = false;
        step.XMaximumTransitions = preset == CouncilXRoundPreset.ReactiveRevisit ? 5 : 3;
        step.XMaximumChildCouncilDepth = Math.Max(1, step.XMaximumChildCouncilDepth);
        _confirmed = false;
        _status = preset == CouncilXRoundPreset.Disabled
            ? $"Cleared X-Round authority from '{step.DisplayName}'."
            : $"Applied the {preset} X-Round starting point to '{step.DisplayName}'. Review the explicit switches before saving.";
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.ApplyXRoundPreset failed.");
            throw;
        }
    }

    /// <summary>Lists the convenience starting points for configurable X-Round step policies.</summary>
    private enum CouncilXRoundPreset
    {
        /// <summary>
        /// Selects the disabled option for <see cref="CouncilXRoundPreset"/>, giving callers a named value for that supported mode or state.
        /// </summary>
        Disabled,
        /// <summary>
        /// Selects the gatekeeper option for <see cref="CouncilXRoundPreset"/>, giving callers a named value for that supported mode or state.
        /// </summary>
        Gatekeeper,
        /// <summary>
        /// Selects the reactive revisit option for <see cref="CouncilXRoundPreset"/>, giving callers a named value for that supported mode or state.
        /// </summary>
        ReactiveRevisit,
        /// <summary>
        /// Selects the derived single model option for <see cref="CouncilXRoundPreset"/>, giving callers a named value for that supported mode or state.
        /// </summary>
        DerivedSingleModel,
        /// <summary>
        /// Selects the derived council option for <see cref="CouncilXRoundPreset"/>, giving callers a named value for that supported mode or state.
        /// </summary>
        DerivedCouncil
    }

    /// <summary>
    /// Adds workflow step for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void AddWorkflowStep()
    {
        try
        {
        foreach (var existing in _editor.WorkflowSteps)
            existing.UseBuiltInBehavior = false;
        _editor.WorkflowSteps.Add(CreateWorkflowStep(_editor.WorkflowSteps.Count));
        NormalizeEditorOrdering();
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.AddWorkflowStep failed.");
            throw;
        }
    }

    /// <summary>
    /// Creates workflow step for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="index">Index value supplied to the council teams operation and used when producing its result.</param>
    /// <returns>The council workflow step definition produced by the operation.</returns>
    private CouncilWorkflowStepDefinition CreateWorkflowStep(int index)
    {
        try
        {
            return new()
    {
        Key = $"round-{index + 1}",
        DisplayName = $"Round {index + 1}",
        SortOrder = (index + 1) * 10,
        Phase = "Discussion",
        Role = "Participant",
        ExecutionMode = "AllMembersSequentialOnEachAIHostParallel",
        RepeatCount = 1,
        MaximumLoopIterations = 1,
        IncludePriorTranscript = true,
        IsEnabled = true,
        CanUseOrganicFunctions = true,
        AutomaticFunctionPolicyMode = CouncilAutomaticFunctionPolicyMode.AllPolicyApproved,
        ToolResultContinuationMode = CouncilToolResultContinuationMode.SameMemberBounded,
        ToolResultContinuationRounds = 2,
        RoleComplianceRetryCount = 1,
        MemberFailureRecoveryMode = CouncilMemberFailureRecoveryMode.RetrySameThenEligibleRolePool,
        MemberFailureRecoveryAttempts = 3,
        FinalAnswerRecoveryEnabled = true,
        FinalAnswerRecoveryMaxOutputTokens = 8192,
        XMaximumTransitions = 3,
        XMaximumChildCouncilDepth = 1,
        PromptTemplate = "Contribute to {{TeamName}} as {{Role}}. Address the original request, consider the prior transcript, and state disagreements or missing information plainly.\n\nUser request:\n{{UserPrompt}}\n\nPrior transcript:\n{{Transcript}}"
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.CreateWorkflowStep failed.");
            throw;
        }
    }

    /// <summary>
    /// Removes workflow step for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="index">Index value supplied to the council teams operation and used when producing its result.</param>
    private void RemoveWorkflowStep(int index)
    {
        try
        {
        if (index < 0 || index >= _editor.WorkflowSteps.Count)
            return;
        _editor.WorkflowSteps.RemoveAt(index);
        MarkWorkflowCustom();
        NormalizeEditorOrdering();
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.RemoveWorkflowStep failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs move workflow step for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    /// <param name="index">Index value supplied to the council teams operation and used when producing its result.</param>
    /// <param name="direction">Direction value supplied to the council teams operation and used when producing its result.</param>
    private void MoveWorkflowStep(int index, int direction)
    {
        try
        {
        var target = index + direction;
        if (index < 0 || index >= _editor.WorkflowSteps.Count || target < 0 || target >= _editor.WorkflowSteps.Count)
            return;
        (_editor.WorkflowSteps[index], _editor.WorkflowSteps[target]) = (_editor.WorkflowSteps[target], _editor.WorkflowSteps[index]);
        MarkWorkflowCustom();
        NormalizeEditorOrdering();
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.MoveWorkflowStep failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs mark workflow custom for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void MarkWorkflowCustom()
    {
        try
        {
        foreach (var step in _editor.WorkflowSteps)
            step.UseBuiltInBehavior = false;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.MarkWorkflowCustom failed.");
            throw;
        }
    }

    /// <summary>
    /// Normalizes editor ordering for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void NormalizeEditorOrdering()
    {
        try
        {
        foreach (var role in _editor.Roles)
        {
            role.MinimumAiParticipants = Math.Max(1, role.MinimumAiParticipants);
            role.MaximumAiParticipants = Math.Max(1, role.MaximumAiParticipants);
            if (role.MinimumAiParticipants > role.MaximumAiParticipants)
                role.MaximumAiParticipants = role.MinimumAiParticipants;
            if (!Enum.IsDefined(typeof(CouncilRoleAiSelectionMode), role.AiSelectionMode))
                role.AiSelectionMode = CouncilRoleAiSelectionMode.AllSelected;
            if (!Enum.IsDefined(typeof(HumanParticipationMode), role.HumanParticipationMode))
                role.HumanParticipationMode = HumanParticipationMode.None;
            if (!Enum.IsDefined(typeof(CouncilRolePerformanceMode), role.PerformanceMode))
                role.PerformanceMode = CouncilRolePerformanceMode.TaskSpecialist;
            if (!Enum.IsDefined(typeof(CouncilRoleLanguageMode), role.LanguageMode))
                role.LanguageMode = CouncilRoleLanguageMode.ModelChoice;
            if (!Enum.IsDefined(typeof(CouncilRoleBoundaryMode), role.BoundaryMode))
                role.BoundaryMode = CouncilRoleBoundaryMode.Bounded;
            role.DistinctAiAssignmentGroup = role.DistinctAiAssignmentGroup?.Trim() ?? string.Empty;
            role.MatchAiParticipantCountToRole = role.MatchAiParticipantCountToRole?.Trim() ?? string.Empty;
            role.PairedRole = role.PairedRole?.Trim() ?? string.Empty;
            role.RuntimeClassKeys ??= [];
            role.RuntimeClassKeys = role.RuntimeClassKeys
                .Select(value => value?.Trim().ToLowerInvariant() ?? string.Empty)
                .Where(value => value.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            role.AssignedModelKeys ??= [];
            role.AssignedModelKeys = role.AssignedModelKeys
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        for (var index = 0; index < _editor.WorkflowSteps.Count; index++)
        {
            var step = _editor.WorkflowSteps[index];
            if (step.SortOrder == 0)
                step.SortOrder = (index + 1) * 10;
            step.RepeatCount = Math.Clamp(step.RepeatCount, 1, 100);
            step.LogicalRoundNumber = Math.Clamp(step.LogicalRoundNumber, 0, 1000);
            if (!Enum.IsDefined(typeof(CouncilTranscriptVisibilityMode), step.TranscriptVisibility))
                step.TranscriptVisibility = CouncilTranscriptVisibilityMode.FullCouncil;
            if (!Enum.IsDefined(typeof(CouncilAutomaticFunctionPolicyMode), step.AutomaticFunctionPolicyMode) || step.AutomaticFunctionPolicyMode == CouncilAutomaticFunctionPolicyMode.Legacy)
                step.AutomaticFunctionPolicyMode = step.CanUseOrganicFunctions
                    ? step.AllowedAutomaticFunctions is { Count: > 0 } ? CouncilAutomaticFunctionPolicyMode.ExactAllowList : CouncilAutomaticFunctionPolicyMode.AllPolicyApproved
                    : CouncilAutomaticFunctionPolicyMode.Disabled;
            step.CanUseOrganicFunctions = step.AutomaticFunctionPolicyMode != CouncilAutomaticFunctionPolicyMode.Disabled;
            step.AllowedAutomaticFunctions ??= [];
            step.AllowedAutomaticFunctions = step.AllowedAutomaticFunctions.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList();
            if (!Enum.IsDefined(typeof(CouncilToolResultContinuationMode), step.ToolResultContinuationMode))
                step.ToolResultContinuationMode = CouncilToolResultContinuationMode.SameMemberBounded;
            step.ToolResultContinuationRounds = step.ToolResultContinuationMode == CouncilToolResultContinuationMode.Disabled
                ? 0
                : Math.Clamp(step.ToolResultContinuationRounds, 1, 6);
            step.RoleComplianceRetryCount = Math.Clamp(step.RoleComplianceRetryCount, 0, 3);
            if (!Enum.IsDefined(typeof(CouncilMemberFailureRecoveryMode), step.MemberFailureRecoveryMode))
                step.MemberFailureRecoveryMode = CouncilMemberFailureRecoveryMode.RetrySameThenEligibleRolePool;
            step.MemberFailureRecoveryAttempts = Math.Clamp(step.MemberFailureRecoveryAttempts, 0, 8);
            step.FinalAnswerRecoveryMaxOutputTokens = Math.Clamp(step.FinalAnswerRecoveryMaxOutputTokens, 128, 32768);
            step.LoopGroup = step.LoopGroup?.Trim() ?? string.Empty;
            step.MaximumLoopIterations = string.IsNullOrWhiteSpace(step.LoopGroup)
                ? 1
                : Math.Clamp(step.MaximumLoopIterations, 1, 100);
            step.LoopCompletionMarker = step.LoopCompletionMarker?.Trim() ?? string.Empty;
            step.MissingWorkspaceFileReadRecoveryAttempts = Math.Clamp(step.MissingWorkspaceFileReadRecoveryAttempts, 0, 100);
            step.RequiredCompletedWorkspaceFiles = Math.Clamp(step.RequiredCompletedWorkspaceFiles, 0, 100000);
            step.WorkspaceFileReadRecoveryPromptTemplate = step.WorkspaceFileReadRecoveryPromptTemplate?.Trim() ?? string.Empty;
            step.XMaximumTransitions = Math.Clamp(step.XMaximumTransitions, 1, 100);
            step.XMaximumChildCouncilDepth = Math.Clamp(step.XMaximumChildCouncilDepth, 1, 10);
            step.XDefaultTargetStepKey = step.XDefaultTargetStepKey?.Trim().ToLowerInvariant() ?? string.Empty;
            step.XChildCouncilTeamKey = step.XChildCouncilTeamKey?.Trim().ToLowerInvariant() ?? string.Empty;
            step.XChildModelName = step.XChildModelName?.Trim() ?? string.Empty;
            step.AsciiFrameWidth = Math.Clamp(step.AsciiFrameWidth, 20, 240);
            step.AsciiFrameHeight = Math.Clamp(step.AsciiFrameHeight, 8, 120);
            step.WorldStepScale = Math.Clamp(step.WorldStepScale, 1, 1000);
        }
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.NormalizeEditorOrdering failed.");
            throw;
        }
    }

    /// <summary>
    /// Refreshes advanced JSON for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void RefreshAdvancedJson()
    {
        try
        {
        _rolesJson = Serialize(_editor.Roles);
        _workflowJson = Serialize(_editor.WorkflowSteps);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method CouncilTeams.RefreshAdvancedJson failed.");
            throw;
        }
    }

    /// <summary>
    /// Applies advanced JSON for <see cref="CouncilTeams"/>, keeping the operation consistent with the state and invariants of the surrounding council teams workflow.
    /// </summary>
    private void ApplyAdvancedJson()
    {
        try
        {
            Logger.LogDebug("Component method CouncilTeams.ApplyAdvancedJson completed.");
            try
            {
                _editor.Roles = Deserialize<List<OrganicCouncilRoleDefinition>>(_rolesJson);
                _editor.WorkflowSteps = Deserialize<List<CouncilWorkflowStepDefinition>>(_workflowJson);
                MarkWorkflowCustom();
                NormalizeEditorOrdering();
                _status = "Applied the advanced JSON to the visual editor. Review the resulting roles and rounds before saving.";
                _hasError = false;
                _confirmed = false;
            }
            catch (System.Text.Json.JsonException ex)
            {
                _status = ex.Message;
                _hasError = true;
                Notifier.ShowError(nameof(CouncilTeams), ex.Message, "Council JSON rejected");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("CouncilTeams.ApplyAdvancedJson failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
}
