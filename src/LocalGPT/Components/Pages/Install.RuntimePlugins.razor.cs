using DevExpress.Blazor;
using DevExpress.Blazor.Office;
using LocalGPT.BusinessObjects;
using LocalGPT.Runtime.Plugins;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Components.Pages;

/// <summary>
/// Renders the install Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
/// </summary>
public partial class Install
{
    private string? RuntimePluginModelInstallationId
    {
        get
        {
            try
            {
                return RuntimePluginDefinitionSupport.ReadModelInstallationId(RuntimePluginDraft.ParameterSchemaJson);
            }
            catch (JsonException)
            {
                return null;
            }
        }
        set
        {
            JsonObject? schema;
            try
            {
                schema = JsonNode.Parse(RuntimePluginDraft.ParameterSchemaJson) as JsonObject;
            }
            catch (JsonException)
            {
                schema = null;
            }

            if (schema is null)
            {
                RuntimePluginStatus = "Correct the parameter JSON schema before selecting a model.";
                return;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                schema.Remove(LocalGPT.Runtime.Plugins.RuntimePluginDefinitionSupport.ModelInstallationProperty);
            }
            else
            {
                schema[LocalGPT.Runtime.Plugins.RuntimePluginDefinitionSupport.ModelInstallationProperty] = value;
                RuntimePluginDraft.RequiresHumanConfirmation = true;
                RuntimePluginDraft.SupportsAutomaticInvocation = false;
                RuntimePluginDraft.IsReadOnly = false;
            }

            RuntimePluginDraft.ParameterSchemaJson = schema.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
    }

    /// <summary>
    /// Gets the runtime plugin kinds collection maintained or exposed by this install instance for downstream processing.
    /// </summary>
    /// <value>The runtime plugin kinds value exposed by <see cref="Install"/>.</value>
    private IReadOnlyList<RuntimePluginKind> RuntimePluginKinds { get; } = Enum.GetValues<RuntimePluginKind>();
    /// <summary>
    /// Stores the in-memory runtime plugin definitions collection maintained internally by <see cref="Install"/> for its current workflow state.
    /// </summary>
    private IReadOnlyList<RuntimePluginDefinition> RuntimePluginDefinitions = Array.Empty<RuntimePluginDefinition>();
    /// <summary>
    /// Stores the internal runtime plugin draft state used by <see cref="Install"/> while executing its surrounding workflow.
    /// </summary>
    private RuntimePluginDefinition RuntimePluginDraft = new();
    /// <summary>Stores DevExpress HTML-editor markup separately from the persisted plain executable source.</summary>
    private string RuntimePluginSourceMarkup = string.Empty;
    /// <summary>Scopes vendor-owned HTML-editor interaction state to the current source generation.</summary>
    private long _runtimePluginEditorRevision;
    /// <summary>Suppresses the automatic InteractiveServer rerender caused by live HTML-editor markup notifications.</summary>
    private bool _suppressRuntimePluginEditorRender;
    /// <summary>Tracks whether the runtime extension editor popup is visible.</summary>
    private bool RuntimePluginEditorVisible;
    /// <summary>Tracks runtime extension persistence/build activity.</summary>
    private bool RuntimePluginBusy;
    private bool RuntimePluginSigningVisible;
    private RuntimePluginDefinition? RuntimePluginToSign;
    [SupplyParameterFromQuery(Name = "pluginStarter")]
    private string? RuntimePluginStarter { get; set; }
    private string? appliedRuntimePluginStarter;
    [SupplyParameterFromQuery(Name = "modelCatalog")]
    private bool OpenModelCatalog { get; set; }
    private bool appliedModelCatalog;
    [SupplyParameterFromQuery(Name = "training")]
    private bool OpenTraining { get; set; }
    private bool appliedTraining;

    /// <summary>Opens the requested runtime plugin starter when navigating from a workbench.</summary>
    protected override void OnParametersSet()
    {
        try
        {
            if (OpenModelCatalog && !appliedModelCatalog)
            {
                ActiveInstallSection = "model-catalog";
                InstallSectionUserSelected = true;
            }
            appliedModelCatalog = OpenModelCatalog;
            if (OpenTraining && !appliedTraining)
            {
                ActiveInstallSection = "training";
                InstallSectionUserSelected = true;
            }
            appliedTraining = OpenTraining;
            if (string.Equals(RuntimePluginStarter, appliedRuntimePluginStarter, StringComparison.Ordinal))
                return;
            appliedRuntimePluginStarter = RuntimePluginStarter;
            if (!Enum.TryParse<RuntimePluginKind>(RuntimePluginStarter, out var kind) ||
                kind is not (RuntimePluginKind.HyperlightWebAssembly or RuntimePluginKind.CompiledAssembly))
                return;
            ActiveInstallSection = "toolchains";
            NewRuntimePlugin();
            RuntimePluginKindChanged(kind);
            InsertRuntimePluginTemplate();
            if (kind == RuntimePluginKind.CompiledAssembly)
                RuntimePluginDraft.ParameterSchemaJson = """
                    {"type":"object","properties":{"name":{"type":"string"}},"required":["name"],"additionalProperties":false}
                    """;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Opening the runtime plugin starter failed.");
            throw;
        }
    }
    /// <summary>
    /// Stores the internal runtime plugin status state used by <see cref="Install"/> while executing its surrounding workflow.
    /// </summary>
    private string RuntimePluginStatus = string.Empty;

    /// <summary>Gets validated compiler/runtime candidates appropriate to the selected extension kind.</summary>
    /// <value>The runtime plugin compiler installations value exposed by <see cref="Install"/>.</value>
    private IReadOnlyList<ProjectCompilerInstallation> RuntimePluginCompilerInstallations => RuntimePluginDraft.Kind switch
    {
        RuntimePluginKind.CSharpScript or RuntimePluginKind.CompiledAssembly => CompilerInstallations
            .Where(item => item.IsEnabled && (string.Equals(item.KnowledgeProfileKey, "dotnet-sdk", StringComparison.OrdinalIgnoreCase) || string.Equals(item.Language, "DotNet", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.LastValidationSucceeded)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList(),
        RuntimePluginKind.JavaScript => CompilerInstallations
            .Where(item => item.IsEnabled && (string.Equals(item.KnowledgeProfileKey, "node", StringComparison.OrdinalIgnoreCase) || string.Equals(item.Language, "JavaScript", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.LastValidationSucceeded)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList(),
        RuntimePluginKind.Python => CompilerInstallations
            .Where(item => item.IsEnabled && (string.Equals(item.KnowledgeProfileKey, "python", StringComparison.OrdinalIgnoreCase) || string.Equals(item.Language, "Python", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.LastValidationSucceeded)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList(),
        _ => Array.Empty<ProjectCompilerInstallation>()
    };

    /// <summary>
    /// Observes live DevExpress HTML-editor markup without feeding the same intermediate document back through an InteractiveServer render.
    /// </summary>
    /// <param name="markup">Current vendor-owned editor markup.</param>
    private void RuntimePluginSourceMarkupChanged(string markup)
    {
        try
        {
            RuntimePluginSourceMarkup = markup ?? string.Empty;
            _suppressRuntimePluginEditorRender = true;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.RuntimePluginSourceMarkupChanged failed.");
            throw;
        }
    }

    /// <summary>
    /// Keeps delayed HTML-editor input observational: the vendor editor owns its caret, selection and live document until an explicit command needs the captured markup.
    /// </summary>
    /// <returns><see langword="true"/> when the Install surface should render; otherwise <see langword="false"/>.</returns>
    protected override bool ShouldRender()
    {
        try
        {
            if (_suppressRuntimePluginEditorRender)
            {
                _suppressRuntimePluginEditorRender = false;
                return false;
            }

            return true;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.ShouldRender failed.");
            throw;
        }
    }


    /// <summary>Keeps the DevExpress HTML editor focused on source editing by retaining only undo/redo and code-block insertion.</summary>
    /// <param name="toolbar">DevExpress HTML-editor toolbar to customize before initialization.</param>
    private void CustomizeRuntimePluginEditorToolbar(IToolbar toolbar)
    {
        try
        {
        ArgumentNullException.ThrowIfNull(toolbar);
        toolbar.Groups.Clear();
        toolbar.Groups.Add(HtmlEditorToolbarGroupNames.UndoRedo);
        toolbar.Groups.Add(HtmlEditorToolbarGroupNames.InsertElement);
        var insertGroup = toolbar.Groups[HtmlEditorToolbarGroupNames.InsertElement];
        insertGroup.Items.Clear();
        insertGroup.Items.Add(HtmlEditorToolbarItemNames.InsertCodeBlock);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.CustomizeRuntimePluginEditorToolbar failed.");
            throw;
        }
    }

    /// <summary>Loads persisted runtime extensions for the Setup workbench.</summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RefreshRuntimePluginsAsync()
    {
        try
        {
            RuntimePluginBusy = true;
            RuntimePluginDefinitions = await RuntimePlugins.ListAsync().ConfigureAwait(false);
            RuntimePluginStatus = $"{RuntimePluginDefinitions.Count} persisted runtime extension(s).";
            await RefreshRuntimePluginSourceProjectsAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Loading runtime extensions failed.");
            RuntimePluginStatus = "Runtime extensions could not be loaded. Review LocalGPT logs.";
        }
        finally
        {
            RuntimePluginBusy = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Performs new runtime plugin for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    private void NewRuntimePlugin()
    {
        try
        {
            OpenNewPluginDraft(NewPluginDraft());
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.NewRuntimePlugin failed.");
            throw;
        }
    }

    private void NewFileReviewPlugin()
    {
        try
        {
            var draft = RuntimePlugins.CreateFileReviewDraft();
            draft.CompilerInstallationId = NewPluginDraft().CompilerInstallationId;
            OpenNewPluginDraft(draft);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Unable to open the file review starter.");
            Notifier.ShowError("Runtime plugins", "Unable to open the file review example.", "Source unavailable");
        }
    }

    private void OpenNewPluginDraft(RuntimePluginDefinition draft)
    {
        try
        {
            RuntimePluginDraft = draft;
            RuntimePluginSourceContext = new RuntimePluginSourceEditContext { PluginId = RuntimePluginDraft.Id };
            RuntimePluginSourceRevisions = [];
            RuntimePluginSourceFiles = [];
            RuntimePluginSourceStatus = string.Empty;
            SyncRuntimePluginEditorFromDraft();
            RuntimePluginEditorVisible = true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Install.OpenNewPluginDraft failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Copies a persisted runtime extension into the editor.</summary>
    /// <param name="plugin">Persisted plugin selected by the user.</param>
    private void EditRuntimePlugin(RuntimePluginDefinition plugin)
    {
        try
        {
        RuntimePluginDraft = ClonePlugin(plugin);
        RuntimePluginSourceContext = new RuntimePluginSourceEditContext { PluginId = RuntimePluginDraft.Id };
        RuntimePluginSourceRevisions = [];
        RuntimePluginSourceFiles = [];
        RuntimePluginSourceStatus = string.Empty;
        SyncRuntimePluginEditorFromDraft();
        RuntimePluginEditorVisible = true;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.EditRuntimePlugin failed.");
            throw;
        }
    }

    /// <summary>
    /// Closes runtime plugin editor for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    private void CloseRuntimePluginEditor()
    {
        try
        {
            RuntimePluginEditorVisible = false;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.CloseRuntimePluginEditor failed.");
            throw;
        }
    }

    /// <summary>Synchronizes the plain executable source into the DevExpress HTML editor as one encoded code block.</summary>
    private void SyncRuntimePluginEditorFromDraft()
    {
        try
        {
        RuntimePluginSourceMarkup = RuntimePluginDefinitionSupport.ToEditorMarkup(RuntimePluginDraft.SourceCode);
        _runtimePluginEditorRevision++;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.SyncRuntimePluginEditorFromDraft failed.");
            throw;
        }
    }

    /// <summary>Synchronizes the DevExpress HTML editor back into plain source before persistence or compilation.</summary>
    private void SyncRuntimePluginDraftFromEditor()
    {
        try
        {
        if (RuntimePluginDraft.Kind is RuntimePluginKind.CSharpScript or RuntimePluginKind.JavaScript or RuntimePluginKind.Python)
            RuntimePluginDraft.SourceCode = RuntimePluginDefinitionSupport.FromEditorMarkup(RuntimePluginSourceMarkup);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.SyncRuntimePluginDraftFromEditor failed.");
            throw;
        }
    }

    /// <summary>Inserts the repository-owned starter template for the selected runtime kind.</summary>
    private void InsertRuntimePluginTemplate()
    {
        try
        {
        RuntimePluginDraft.SourceCode = RuntimePlugins.GetTemplate(RuntimePluginDraft.Kind);
        if (RuntimePluginDraft.Kind == RuntimePluginKind.CompiledAssembly)
        {
            RuntimePluginDraft.EntryAssemblyName = LocalGPT.Runtime.Plugins.RuntimePluginDefinitionSupport.GeneratedAssemblyName;
            RuntimePluginDraft.EntryTypeName = "LocalGptUserRuntimePlugin";
            RuntimePluginDraft.PackagePayloadBase64 = string.Empty;
            RuntimePluginDraft.PackageSignature = string.Empty;
        }
        if (RuntimePluginDraft.Kind == RuntimePluginKind.HyperlightWebAssembly)
        {
            RuntimePluginDraft.PackagePayloadBase64 = string.Empty;
            RuntimePluginDraft.LastBuildStatus = "NotBuilt";
        }
        SyncRuntimePluginEditorFromDraft();
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.InsertRuntimePluginTemplate failed.");
            throw;
        }
    }

    /// <summary>Updates the selected runtime kind and resets an incompatible compiler selection without discarding source text.</summary>
    /// <param name="kind">New runtime-extension kind selected by the local user.</param>
    private void RuntimePluginKindChanged(RuntimePluginKind kind)
    {
        try
        {
        SyncRuntimePluginDraftFromEditor();
        if (RuntimePluginDraft.Kind != kind &&
            (kind is RuntimePluginKind.HyperlightWebAssembly or RuntimePluginKind.CompiledAssembly ||
             RuntimePluginDraft.Kind is RuntimePluginKind.HyperlightWebAssembly or RuntimePluginKind.CompiledAssembly))
        {
            RuntimePluginDraft.SourceCode = string.Empty;
            RuntimePluginDraft.PackagePayloadBase64 = string.Empty;
            RuntimePluginDraft.PackageSignature = string.Empty;
            RuntimePluginDraft.LastBuildStatus = "NotBuilt";
            if (kind == RuntimePluginKind.HyperlightWebAssembly)
                RuntimePluginModelInstallationId = null;
        }
        RuntimePluginDraft.Kind = kind;
        if (RuntimePluginCompilerInstallations.All(item => item.Id != RuntimePluginDraft.CompilerInstallationId))
            RuntimePluginDraft.CompilerInstallationId = RuntimePluginCompilerInstallations.FirstOrDefault()?.Id;
        SyncRuntimePluginEditorFromDraft();
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.RuntimePluginKindChanged failed.");
            throw;
        }
    }

    private async Task LoadRuntimePluginModuleAsync(InputFileChangeEventArgs selection)
    {
        var maximumSize = HyperlightWebAssemblyPluginHost.MaximumModuleBytes;
        if (selection.File.Size > maximumSize)
        {
            RuntimePluginStatus = $"Choose a WebAssembly binary no larger than {maximumSize / 1024} KiB.";
            return;
        }

        try
        {
            await using var stream = selection.File.OpenReadStream(maximumSize);
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes).ConfigureAwait(true);
            var payload = Convert.ToBase64String(bytes.ToArray());
            if (!RuntimePluginDefinitionSupport.TryReadWebAssemblyModule(payload, out _))
            {
                RuntimePluginStatus = "Choose a valid WebAssembly version 1 binary.";
                return;
            }
            RuntimePluginDraft.SourceCode = string.Empty;
            RuntimePluginDraft.PackagePayloadBase64 = payload;
            RuntimePluginDraft.LastBuildStatus = "NotBuilt";
            RuntimePluginStatus = "Module is ready for validation in Hyperlight. Save and build to load it.";
        }
        catch (IOException exception)
        {
            Logger.LogWarning(exception, "Could not read the selected WASI module.");
            RuntimePluginStatus = "Could not read the selected module.";
        }
    }

    /// <summary>Persists the current runtime extension definition after explicit local action.</summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task SaveRuntimePluginAsync()
    {
        try
        {
            RuntimePluginBusy = true;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false) /* renderer dispatch */;
            SyncRuntimePluginDraftFromEditor();
            var saved = await RuntimePlugins.SaveAsync(new SaveRuntimePluginRequest { Plugin = RuntimePluginDraft, UserConfirmed = true }).ConfigureAwait(false);
            await RuntimePluginCatalog.SynchronizeAsync().ConfigureAwait(false);
            RuntimePluginDraft = ClonePlugin(saved);
            RuntimePluginSourceContext.PluginId = RuntimePluginDraft.Id;
            RuntimePluginSourceContext.SelectionVersion++;
            SyncRuntimePluginEditorFromDraft();
            RuntimePluginDefinitions = await RuntimePlugins.ListAsync().ConfigureAwait(false);
            RuntimePluginStatus = $"Saved runtime extension {saved.FunctionName}. Build/load remains a separate explicit action.";
            if (!RuntimePluginEditorVisible)
                Notifier.ShowSuccess(toastName, RuntimePluginStatus, "Runtime extensions");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Saving runtime extension failed; executable source content was omitted from logs.");
            RuntimePluginStatus = exception.Message;
            if (!RuntimePluginEditorVisible)
                Notifier.ShowError(toastName, RuntimePluginStatus, "Runtime extensions");
        }
        finally
        {
            RuntimePluginBusy = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    /// <summary>Saves the current definition and immediately performs the separate explicit build/load action.</summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task SaveAndBuildRuntimePluginAsync()
    {
        try
        {
            RuntimePluginBusy = true;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false) /* renderer dispatch */;
            SyncRuntimePluginDraftFromEditor();
            var saved = await RuntimePlugins.SaveAsync(new SaveRuntimePluginRequest { Plugin = RuntimePluginDraft, UserConfirmed = true }).ConfigureAwait(false);
            var result = saved.Kind == RuntimePluginKind.CompiledAssembly
                ? await RuntimePlugins.BuildPackageAsync(saved.Id, userConfirmed: true).ConfigureAwait(false)
                : await RuntimePlugins.BuildAndLoadAsync(saved.Id, userConfirmed: true).ConfigureAwait(false);
            await RuntimePluginCatalog.SynchronizeAsync().ConfigureAwait(false);
            RuntimePluginDraft = ClonePlugin((await RuntimePlugins.ListAsync().ConfigureAwait(false)).First(item => item.Id == saved.Id));
            RuntimePluginSourceContext.PluginId = RuntimePluginDraft.Id;
            RuntimePluginSourceContext.SelectionVersion++;
            SyncRuntimePluginEditorFromDraft();
            RuntimePluginDefinitions = await RuntimePlugins.ListAsync().ConfigureAwait(false);
            RuntimePluginStatus = $"{result.Status}: {result.Message}";
            if (!RuntimePluginEditorVisible)
            {
                if (result.Succeeded)
                    Notifier.ShowSuccess(toastName, RuntimePluginStatus, "Runtime extensions");
                else
                    Notifier.ShowWarning(toastName, RuntimePluginStatus, "Runtime extensions");
            }
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Saving/building runtime extension failed; executable source content was omitted from logs.");
            RuntimePluginStatus = exception.Message;
            if (!RuntimePluginEditorVisible)
                Notifier.ShowError(toastName, RuntimePluginStatus, "Runtime extensions");
        }
        finally
        {
            RuntimePluginBusy = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    /// <summary>Builds/materializes and activates one explicitly selected runtime extension.</summary>
    /// <param name="id">Persisted runtime extension identifier.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task BuildRuntimePluginAsync(Guid id)
    {
        try { return RunRuntimePluginActionAsync(id, RuntimePlugins.BuildAndLoadAsync); }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Starting plugin load failed.");
            throw;
        }
    }

    private async Task RunRuntimePluginActionAsync(Guid id, Func<Guid, bool, CancellationToken, Task<RuntimePluginBuildResult>> action)
    {
        try
        {
            RuntimePluginBusy = true;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false) /* renderer dispatch */;
            var result = await action(id, true, CancellationToken.None).ConfigureAwait(false);
            await RuntimePluginCatalog.SynchronizeAsync().ConfigureAwait(false);
            RuntimePluginStatus = $"{result.Status}: {result.Message}";
            RuntimePluginDefinitions = await RuntimePlugins.ListAsync().ConfigureAwait(false);
            if (result.Succeeded)
                Notifier.ShowSuccess(toastName, RuntimePluginStatus, "Runtime extensions");
            else
                Notifier.ShowWarning(toastName, RuntimePluginStatus, "Runtime extensions");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Runtime extension action failed for {PluginId}.", id);
            RuntimePluginStatus = exception.Message;
            Notifier.ShowError(toastName, RuntimePluginStatus, "Runtime extensions");
        }
        finally
        {
            RuntimePluginBusy = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private void ReviewRuntimePluginSignature(RuntimePluginDefinition plugin)
    {
        try
        {
            RuntimePluginToSign = plugin;
            RuntimePluginSigningVisible = true;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Opening plugin signature review failed.");
            throw;
        }
    }

    private async Task ConfirmRuntimePluginSignatureAsync()
    {
        try
        {
            if (RuntimePluginToSign is not { } reviewed)
                return;
            RuntimePluginSigningVisible = false;
            RuntimePluginToSign = null;
            await RunRuntimePluginActionAsync(reviewed.Id, (id, confirmed, token) =>
                RuntimePlugins.SignPackageAsync(id, reviewed.UpdatedAtUtc, confirmed, token)).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Signing the reviewed plugin failed.");
            throw;
        }
    }

    private async Task LoadRuntimePluginPackageAsync(InputFileChangeEventArgs args)
    {
        try
        {
            await using var stream = args.File.OpenReadStream(LocalGPT.Runtime.Plugins.RuntimePluginDefinitionSupport.MaximumManagedPackageBytes);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer).ConfigureAwait(false);
            RuntimePluginDraft.PackagePayloadBase64 = Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length);
            RuntimePluginDraft.PackageSignature = string.Empty;
            RuntimePluginDraft.SourceCode = string.Empty;
            RuntimePluginStatus = "Package attached. Save the definition before reviewing the package signature.";
        }
        catch (IOException exception)
        {
            Logger.LogWarning("Plugin package upload failed ({ExceptionType}).", exception.GetType().Name);
            RuntimePluginStatus = "Select a ZIP package up to 16 MiB.";
        }
    }

    /// <summary>
    /// Deletes runtime plugin for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="id">Persisted runtime extension identifier.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task DeleteRuntimePluginAsync(Guid id)
    {
        try
        {
            RuntimePluginBusy = true;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false) /* renderer dispatch */;
            await RuntimePlugins.DeleteAsync(id, userConfirmed: true).ConfigureAwait(false);
            await RuntimePluginCatalog.SynchronizeAsync().ConfigureAwait(false);
            RuntimePluginDefinitions = await RuntimePlugins.ListAsync().ConfigureAwait(false);
            RuntimePluginStatus = "Runtime extension removed.";
            Notifier.ShowSuccess(toastName, RuntimePluginStatus, "Runtime extensions");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Deleting runtime extension {PluginId} failed.", id);
            RuntimePluginStatus = exception.Message;
            Notifier.ShowError(toastName, RuntimePluginStatus, "Runtime extensions");
        }
        finally
        {
            RuntimePluginBusy = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    /// <summary>Creates the default persisted runtime-extension draft and prefers a validated .NET SDK when available.</summary>
    /// <returns>A detached runtime-extension definition ready for editor binding.</returns>
    private RuntimePluginDefinition NewPluginDraft()
    {
        try
        {
            return new()
    {
        Name = "New runtime extension",
        FunctionName = "plugin.example",
        Purpose = "Describe what this runtime extension provides.",
        SafetyNotes = "User-authored executable code. Review source and permissions before build/load.",
        Kind = RuntimePluginKind.CSharpScript,
        CompilerInstallationId = CompilerInstallations.FirstOrDefault(item => item.IsEnabled && string.Equals(item.KnowledgeProfileKey, "dotnet-sdk", StringComparison.OrdinalIgnoreCase) && item.LastValidationSucceeded)?.Id,
        RequiresHumanConfirmation = true,
        IsReadOnly = true,
        AvailableToAi = true,
        IsEnabled = true
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.NewPluginDraft failed.");
            throw;
        }
    }

    /// <summary>Creates a detached editor copy of one persisted runtime-extension definition.</summary>
    /// <param name="source">Persisted definition to copy without attaching it to the editor state.</param>
    /// <returns>A detached editable definition.</returns>
    private RuntimePluginDefinition ClonePlugin(RuntimePluginDefinition source)
    {
        try
        {
            return new()
    {
        Id = source.Id,
        Name = source.Name,
        FunctionName = source.FunctionName,
        Purpose = source.Purpose,
        SafetyNotes = source.SafetyNotes,
        ParameterSchemaJson = source.ParameterSchemaJson,
        Kind = source.Kind,
        SourceCode = source.SourceCode,
        PackagePayloadBase64 = source.PackagePayloadBase64,
        EntryAssemblyName = source.EntryAssemblyName,
        EntryTypeName = source.EntryTypeName,
        CompilerInstallationId = source.CompilerInstallationId,
        IsEnabled = source.IsEnabled,
        AvailableToAi = source.AvailableToAi,
        IsReadOnly = source.IsReadOnly,
        RequiresHumanConfirmation = source.RequiresHumanConfirmation,
        SupportsAutomaticInvocation = source.SupportsAutomaticInvocation,
        ContentHash = source.ContentHash,
        PackageSignature = source.PackageSignature,
        LastBuildStatus = source.LastBuildStatus,
        LastBuildMessage = source.LastBuildMessage,
        LastLoadedAtUtc = source.LastLoadedAtUtc,
        CreatedAtUtc = source.CreatedAtUtc,
        UpdatedAtUtc = source.UpdatedAtUtc
    };
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.RuntimePlugins.ClonePlugin failed.");
            throw;
        }
    }
}
