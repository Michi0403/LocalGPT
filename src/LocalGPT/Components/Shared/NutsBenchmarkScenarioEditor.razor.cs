using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace LocalGPT.Components.Shared;

/// <summary>Edits a scenario draft and converts it into the existing NUTS benchmark definition.</summary>
public partial class NutsBenchmarkScenarioEditor
{
    private readonly LocalGptSelectionOption<JsonValueKind>[] ValueKinds =
    [
        new(JsonValueKind.String, "Text"),
        new(JsonValueKind.Number, "Number"),
        new(JsonValueKind.True, "Boolean"),
        new(JsonValueKind.Null, "Null"),
        new(JsonValueKind.Object, "Object"),
        new(JsonValueKind.Array, "Array")
    ];

    [Inject] private ICouncilTeamConfigurationService Teams { get; set; } = null!;
    [Inject] private NutsBenchmarkAssessment Assessment { get; set; } = null!;
    [Parameter] public string InitialJson { get; set; } = string.Empty;
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback SaveDefault { get; set; }
    [Parameter] public string SaveStatus { get; set; } = string.Empty;

    private IReadOnlyList<OrganicCouncilTeamDefinition> teams = [];
    private List<CaseDraft> cases = [];
    private Guid selectedCaseId;
    private string scenarioName = string.Empty;
    private string scenarioId = string.Empty;
    private int? revision;
    private bool heldOut;
    private List<NutsScenarioAttachment>? attachments;
    private bool loadingTeams = true;
    private string teamError = string.Empty;
    private string editorMessage = string.Empty;
    private string jsonText = string.Empty;
    private bool jsonPending;
    private bool loadingPackage;
    private NutsBenchmarkScenario? previousDraft;

    private int CurrentIndex => cases.FindIndex(item => item.Id == selectedCaseId);
    private CaseDraft? CurrentCase => cases.Find(item => item.Id == selectedCaseId);

    protected override async Task OnInitializedAsync()
    {
        if (!string.IsNullOrWhiteSpace(InitialJson))
        {
            jsonText = InitialJson;
            try
            {
                LoadDefinition(Assessment.Parse(InitialJson));
            }
            catch (ArgumentException)
            {
                editorMessage = "The saved scenario could not be read. Repair it in the JSON editor or create a scenario in the form.";
            }
        }

        try
        {
            teams = (await Teams.GetTeamsAsync()).Where(team => team.IsEnabled && !team.IsDeleted)
                .OrderBy(team => team.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Reading Council teams for the NUTS scenario editor failed.");
            teamError = "Council teams could not be loaded. Reopen the page to retry.";
        }
        finally
        {
            loadingTeams = false;
        }
    }

    internal NutsBenchmarkScenario GetScenario()
    {
        try
        {
            if (loadingPackage || jsonPending)
                throw new ArgumentException("Complete or discard the pending import before running or saving the scenario.");

            Guid? identity = null;
            if (!string.IsNullOrWhiteSpace(scenarioId))
            {
                if (!Guid.TryParse(scenarioId, out var parsedId))
                    throw new ArgumentException("Enter a valid scenario ID or leave the ID and revision blank.");
                identity = parsedId;
            }

            var scenario = new NutsBenchmarkScenario
            {
                Name = scenarioName,
                ScenarioId = identity,
                Revision = revision,
                HeldOut = heldOut,
                Attachments = attachments?.ToList(),
                Cases = cases.Select(item => item.ToDefinition()).ToList()
            };
            Assessment.ValidateDefinition(scenario);
            if (Assessment.Serialize(scenario).Length > NutsBenchmarkAssessment.MaximumScenarioCharacters)
                throw new ArgumentException("The serialized scenario exceeds the benchmark’s size limit.");
            return scenario;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.GetScenario failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void OpenPractice(NutsBenchmarkScenario scenario)
    {
        try
        {
            var empty = cases.Count == 0 && !loadingPackage && !jsonPending && !heldOut && attachments == null &&
                revision == null && scenarioId.Length == 0 && scenarioName.Length == 0 && jsonText.Length == 0;
            previousDraft = empty ? null : GetScenario();
            LoadDefinition(scenario);
            jsonText = Assessment.Serialize(scenario);
            editorMessage = "Opened in the editor only. Check the questions and keys before running.";
            StateHasChanged();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.OpenPractice failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void SwapDrafts()
    {
        try
        {
            try { if (previousDraft != null) OpenPractice(previousDraft); }
            catch (ArgumentException ex) { editorMessage = ex.Message; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.SwapDrafts failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void LoadDefinition(NutsBenchmarkScenario scenario)
    {
        try
        {
            scenarioName = scenario.Name ?? string.Empty;
            scenarioId = scenario.ScenarioId?.ToString() ?? string.Empty;
            revision = scenario.Revision;
            heldOut = scenario.HeldOut;
            attachments = scenario.Attachments?.ToList();
            cases = scenario.Cases?.Where(item => item is not null).Select(item => new CaseDraft(item)).ToList() ?? [];
            selectedCaseId = cases.FirstOrDefault()?.Id ?? Guid.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.LoadDefinition failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<LocalGptSelectionOption<string>> TeamOptions(string selected)
    {
        try
        {
            return WithSavedOption(
        teams.Select(team => new LocalGptSelectionOption<string>(team.Key, team.DisplayName)), selected);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.TeamOptions failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<LocalGptSelectionOption<string>> RoleOptions(CaseDraft item)
    {
        try
        {
            return WithSavedOption(
        teams.FirstOrDefault(team => string.Equals(team.Key, item.TeamKey.Trim(), StringComparison.OrdinalIgnoreCase))?.Roles
            .Where(role => role.HumanParticipationMode != HumanParticipationMode.HumanOnly)
            .Select(role => new LocalGptSelectionOption<string>(role.Role, role.Role)) ?? [], item.Role);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.RoleOptions failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<LocalGptSelectionOption<string>> WithSavedOption(
        IEnumerable<LocalGptSelectionOption<string>> options, string selected)
    {
        try
        {
            var items = options.Select(option => string.Equals(option.Value, selected.Trim(), StringComparison.OrdinalIgnoreCase)
                ? new LocalGptSelectionOption<string>(selected, option.Label) : option).ToList();
            if (!string.IsNullOrWhiteSpace(selected) && !items.Any(option => option.Value == selected))
                items.Insert(0, new(selected, $"{selected} (saved selection)"));
            return items;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.WithSavedOption failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void ChangeTeam(CaseDraft item, string? key)
    {
        try
        {
            if (item.TeamKey == key)
                return;
            item.TeamKey = key ?? string.Empty;
            item.Role = string.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.ChangeTeam failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void AddCase()
    {
        try
        {
            var previous = CurrentCase;
            var item = new CaseDraft
            {
                TeamKey = previous?.TeamKey ?? string.Empty,
                Role = previous?.Role ?? string.Empty,
                Answers = [new()]
            };
            cases = [..cases, item];
            selectedCaseId = item.Id;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.AddCase failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void DuplicateCase()
    {
        try
        {
            if (CurrentCase is not { } original)
                return;
            var item = new CaseDraft
            {
                TeamKey = original.TeamKey,
                Role = original.Role,
                Prompt = original.Prompt,
                Family = original.Family,
                Difficulty = original.Difficulty,
                Answers = original.Answers.Select(answer => answer.Copy()).ToList()
            };
            cases = [..cases, item];
            selectedCaseId = item.Id;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.DuplicateCase failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void MoveCase(int offset)
    {
        try
        {
            var from = CurrentIndex;
            var to = from + offset;
            if (from < 0 || to < 0 || to >= cases.Count)
                return;
            (cases[from], cases[to]) = (cases[to], cases[from]);
            cases = [..cases];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.MoveCase failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void RemoveCase()
    {
        try
        {
            var index = CurrentIndex;
            if (index < 0)
                return;
            cases.RemoveAt(index);
            cases = [..cases];
            selectedCaseId = cases.Count == 0 ? Guid.Empty : cases[Math.Min(index, cases.Count - 1)].Id;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.RemoveCase failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void AssignIdentity()
    {
        try
        {
            scenarioId = Guid.NewGuid().ToString();
            revision = 1;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.AssignIdentity failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void EditJson(string value)
    {
        try
        {
            jsonText = value;
            jsonPending = true;
            editorMessage = "Apply the JSON to the form to use these edits.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.EditJson failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void ImportJson()
    {
        try
        {
            try
            {
                var definition = Assessment.Parse(jsonText);
                Assessment.ValidateDefinition(definition);
                LoadDefinition(definition);
                jsonPending = false;
                editorMessage = "JSON loaded into the form.";
            }
            catch (ArgumentException exception)
            {
                editorMessage = exception.Message;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.ImportJson failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task ImportPackageAsync(InputFileChangeEventArgs selection)
    {
        try
        {
            if (Disabled || loadingPackage) return;
            loadingPackage = true;
            try
            {
                await using var input = selection.File.OpenReadStream(NutsBenchmarkAssessment.MaximumScenarioCharacters);
                using var buffer = new MemoryStream();
                await input.CopyToAsync(buffer);
                buffer.Position = 0;
                LoadDefinition(Assessment.ImportPackage(buffer));
                jsonPending = false;
                jsonText = string.Empty;
                editorMessage = "Scenario ZIP and its verified reference files loaded.";
            }
            catch (Exception exception) when (exception is IOException or ArgumentException or InvalidDataException or InvalidOperationException or NotSupportedException)
            {
                jsonPending = true;
                editorMessage = exception.Message + " Correct the import or discard it to use the previous form.";
            }
            finally { loadingPackage = false; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.ImportPackageAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void ExportJson()
    {
        try
        {
            try
            {
                jsonText = Assessment.Serialize(GetScenario());
                editorMessage = "JSON generated from the form. You can copy it from the editor.";
            }
            catch (ArgumentException exception)
            {
                editorMessage = exception.Message;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.ExportJson failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void DiscardJson()
    {
        try
        {
            jsonPending = false;
            jsonText = string.Empty;
            editorMessage = "Pending import discarded. Your form values are available.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("NutsBenchmarkScenarioEditor.DiscardJson failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed class CaseDraft
    {
        public NutsCaseDifficulty? Difficulty { get; set; }
        public string Family { get; set; } = string.Empty;
        public Guid Id { get; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Untitled case" : Name;
        public string TeamKey { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string Prompt { get; set; } = string.Empty;
        public List<AnswerDraft> Answers { get; set; } = [];

        public CaseDraft() { }

        public CaseDraft(NutsBenchmarkCase item)
        {
            Name = item.Name ?? string.Empty;
            Difficulty = item.Difficulty;
            Family = item.Family ?? string.Empty;
            TeamKey = item.TeamKey ?? string.Empty;
            Role = item.Role ?? string.Empty;
            Prompt = item.Prompt ?? string.Empty;
            Answers = item.Expected?.Select(pair => new AnswerDraft(pair.Key, pair.Value)).ToList() ?? [];
        }

        public NutsBenchmarkCase ToDefinition()
        {
            var expected = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var answer in Answers)
            {
                if (string.IsNullOrWhiteSpace(answer.Name) || expected.ContainsKey(answer.Name))
                    throw new ArgumentException($"Case “{DisplayName}” needs a unique name for each expected property.");
                expected.Add(answer.Name, answer.ToValue(DisplayName));
            }
            return new NutsBenchmarkCase { Name = Name, TeamKey = TeamKey, Role = Role, Prompt = Prompt, Expected = expected,
                Difficulty = Difficulty,
                Family = string.IsNullOrWhiteSpace(Family) ? null : Family.Trim() };
        }
    }

    private sealed class AnswerDraft
    {
        public string Name { get; set; } = string.Empty;
        public JsonValueKind Kind { get; set; } = JsonValueKind.String;
        public string Text { get; set; } = string.Empty;
        public bool Boolean { get; set; }

        public AnswerDraft() { }

        public AnswerDraft(string name, JsonElement value)
        {
            Name = name;
            Kind = value.ValueKind == JsonValueKind.False ? JsonValueKind.True : value.ValueKind;
            Boolean = value.ValueKind == JsonValueKind.True;
            Text = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? string.Empty,
                JsonValueKind.Number or JsonValueKind.Object or JsonValueKind.Array => value.GetRawText(),
                _ => string.Empty
            };
        }

        public AnswerDraft Copy() => new() { Name = Name, Kind = Kind, Text = Text, Boolean = Boolean };

        public JsonElement ToValue(string caseName)
        {
            switch (Kind)
            {
                case JsonValueKind.String: return JsonSerializer.SerializeToElement(Text ?? string.Empty);
                case JsonValueKind.True: return JsonSerializer.SerializeToElement(Boolean);
                case JsonValueKind.Null: return JsonSerializer.SerializeToElement<object?>(null);
            }

            try
            {
                using var document = JsonDocument.Parse(Text ?? string.Empty);
                if (document.RootElement.ValueKind == Kind)
                    return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                // Report the affected case and field without logging the supplied value.
            }
            throw new ArgumentException($"Enter a valid {Kind.ToString().ToLowerInvariant()} for “{Name}” in case “{caseName}”.");
        }
    }
}
