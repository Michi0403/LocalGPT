using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Text.Json;

namespace LocalGPT.Components.Pages
{
    /// <summary>
    /// Renders the install Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
    /// </summary>
    public partial class Install
    {
        /// <summary>
        /// Stores the internal local AI status state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private LocalAiRuntimeStatus? LocalAiStatus;
        /// <summary>
        /// Stores the internal local AI runtime policy state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private LocalAiRuntimeConfiguration? LocalAiRuntimePolicy;
        /// <summary>
        /// Stores the in-memory local AI python candidates collection maintained internally by <see cref="Install"/> for its current workflow state.
        /// </summary>
        private IReadOnlyList<PythonRuntimeCandidate> LocalAiPythonCandidates = [];
        /// <summary>
        /// Stores the in-memory local AI package profiles collection maintained internally by <see cref="Install"/> for its current workflow state.
        /// </summary>
        private IReadOnlyList<LocalAiPackageProfile> LocalAiPackageProfiles = [];
        private IReadOnlyDictionary<string, string[]> LocalAiDetectedAcceleratorProfiles = new Dictionary<string, string[]>();
        /// <summary>
        /// Stores the in-memory local AI installed models collection maintained internally by <see cref="Install"/> for its current workflow state.
        /// </summary>
        private IReadOnlyList<LocalAiModelInstallation> LocalAiInstalledModels = [];
        /// <summary>
        /// Stores the in-memory local AI known models collection maintained internally by <see cref="Install"/> for its current workflow state.
        /// </summary>
        private IReadOnlyList<LocalAiKnownModelDefinition> LocalAiKnownModels = [];
        /// <summary>
        /// Stores the in-memory local AI search results collection maintained internally by <see cref="Install"/> for its current workflow state.
        /// </summary>
        private IReadOnlyList<HuggingFaceModelSearchResult> LocalAiSearchResults = [];
        /// <summary>
        /// Stores the internal local AI whisper variant state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private string LocalAiWhisperVariant = "base";
        /// <summary>
        /// Gets the local AI device options collection maintained or exposed by this install instance for downstream processing.
        /// </summary>
        /// <value>The local AI device options value exposed by <see cref="Install"/>.</value>
        private IReadOnlyList<string> LocalAiDeviceOptions { get; } = ["auto", "cpu", "cuda", "cuda:0", "cuda:1", "cuda:2", "mps", "xpu", "xpu:0", "xpu:1", "xpu:2"];
        /// <summary>
        /// Gets the python memory strategy options collection maintained or exposed by this install instance for downstream processing.
        /// </summary>
        /// <value>The python memory strategy options value exposed by <see cref="Install"/>.</value>
        private IReadOnlyList<string> PythonMemoryStrategyOptions { get; } = ["native", "model_cpu_offload", "sequential_cpu_offload", "balanced"];
        /// <summary>
        /// Gets the local AI speech task options collection maintained or exposed by this install instance for downstream processing.
        /// </summary>
        /// <value>The local AI speech task options value exposed by <see cref="Install"/>.</value>
        private IReadOnlyList<string> LocalAiSpeechTaskOptions { get; } = ["transcribe", "translate"];
        /// <summary>
        /// Gets the local AI whisper variant options collection maintained or exposed by this install instance for downstream processing.
        /// </summary>
        /// <value>The local AI whisper variant options value exposed by <see cref="Install"/>.</value>
        private IReadOnlyList<string> LocalAiWhisperVariantOptions => LocalAiKnownModels
            .FirstOrDefault(item => item.Key.Equals("openai-whisper", StringComparison.OrdinalIgnoreCase))?.Variants
            .Select(item => item.Key)
            .ToList() ?? ["tiny", "base", "small", "medium", "large-v3", "turbo"];
        /// <summary>
        /// Gets the local AI capability options collection maintained or exposed by this install instance for downstream processing.
        /// </summary>
        /// <value>The local AI capability options value exposed by <see cref="Install"/>.</value>
        private IReadOnlyList<LocalAiCapability> LocalAiCapabilityOptions { get; } = Enum.GetValues<LocalAiCapability>();
        /// <summary>
        /// Stores the internal local AI search capability state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private LocalAiCapability LocalAiSearchCapability = LocalAiCapability.Unknown;
        /// <summary>
        /// Stores the internal local AI manual capability state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private LocalAiCapability LocalAiManualCapability = LocalAiCapability.Unknown;
        private bool LocalAiSnapshotOnly;

        private IEnumerable<LocalAiCapability> LocalAiInstallCapabilityOptions =>
            LocalAiCapabilityOptions.Where(capability => capability == LocalAiCapability.Unknown || LocalAiRuntime.SupportsModelCapability(capability));

        private LocalAiCapability LocalAiResultCapability;
        /// <summary>
        /// Stores the internal local AI search query state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private string LocalAiSearchQuery = string.Empty;
        /// <summary>
        /// Stores the internal local AI status text state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private string LocalAiStatusText = string.Empty;
        /// <summary>
        /// Stores the internal local AI search sort state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private HuggingFaceModelSort LocalAiSearchSort = HuggingFaceModelSort.Downloads;
        /// <summary>
        /// Gets the local AI search sort options collection maintained or exposed by this install instance for downstream processing.
        /// </summary>
        /// <value>The local AI search sort options value exposed by <see cref="Install"/>.</value>
        private IReadOnlyList<HuggingFaceModelSort> LocalAiSearchSortOptions { get; } = Enum.GetValues<HuggingFaceModelSort>();
        /// <summary>
        /// Stores the internal local AI busy state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private bool LocalAiBusy;

        private string? LocalAiOperation;

        private IProgress<string> ShowLocalAiProgress(string operation)
        {
            try
            {
                LocalAiOperation = operation;
                return new Progress<string>(message =>
                {
                    if (!LocalAiBusy || LocalAiOperation != operation)
                        return;

                    LocalAiStatusText = message;
                    StateHasChanged();
                });
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                Logger.LogError("Install.ShowLocalAiProgress failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        private async Task LoadLocalAiRuntimeStateAsync()
        {
            try
            {
                LocalAiStatus = await LocalAiRuntime.GetStatusAsync();
                PythonTaskRows = PythonJobs.ListJobs(100);
                LocalAiRuntimePolicy = await LocalAiRuntime.GetRuntimeConfigurationAsync();
                LocalAiWhisperVariant = LocalAiRuntimePolicy.DefaultWhisperModel;
                LocalAiPackageProfiles = LocalAiRuntime.GetPackageProfiles();
                LocalAiDetectedAcceleratorProfiles = await LocalAiRuntime.GetDetectedAcceleratorProfilesAsync();
                LocalAiInstalledModels = LocalAiRuntime.GetInstalledModels();
                LocalAiKnownModels = LocalAiAcquisition.GetKnownModels();
                if (TrainingSettingJson is null)
                    LoadTrainingSetting(TrainingSettingKey);
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                Logger.LogError("Install.LoadLocalAiRuntimeStateAsync failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }
        /// <summary>
        /// Stores the internal local AI trust remote code state used by <see cref="Install"/> while executing its surrounding workflow.
        /// </summary>
        private bool LocalAiTrustRemoteCode;

        /// <summary>
        /// Refreshes local AI runtime for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task RefreshLocalAiRuntimeAsync()
        {
            try
            {
                LocalAiBusy = true;
                await LoadLocalAiRuntimeStateAsync();
            }
            catch (Exception exception)
            {
                Logger.LogError("Refreshing the Local AI runtime workbench failed with {ExceptionType}; exception text and runtime paths were omitted from logs.", exception.GetType().Name);
                LocalAiOperation = null;
                LocalAiStatusText = "Local AI runtime status could not be loaded. Review LocalGPT logs.";
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }


        /// <summary>
        /// Persists local AI runtime policy for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task SaveLocalAiRuntimePolicyAsync()
        {
            if (LocalAiRuntimePolicy is null)
                return;
            try
            {
                LocalAiBusy = true;
                LocalAiStatusText = "Saving managed Python/Whisper execution policy...";
                LocalAiRuntimePolicy = await LocalAiRuntime.UpdateRuntimeConfigurationAsync(new LocalAiRuntimeConfigurationChangeRequest
                {
                    UseIsolatedWorker = LocalAiRuntimePolicy.UseIsolatedWorker,
                    DefaultDevice = LocalAiRuntimePolicy.DefaultDevice,
                    DefaultMemoryStrategy = LocalAiRuntimePolicy.DefaultMemoryStrategy,
                    MaxParallelProcessJobs = LocalAiRuntimePolicy.MaxParallelProcessJobs,
                    DefaultWhisperModel = LocalAiRuntimePolicy.DefaultWhisperModel,
                    DefaultSpeechLanguage = LocalAiRuntimePolicy.DefaultSpeechLanguage,
                    DefaultSpeechTask = LocalAiRuntimePolicy.DefaultSpeechTask,
                    DefaultSpeechInitialPrompt = LocalAiRuntimePolicy.DefaultSpeechInitialPrompt,
                    QueueCapacity = LocalAiRuntimePolicy.QueueCapacity,
                    MaximumInputMegabytes = LocalAiRuntimePolicy.MaximumInputMegabytes,
                    MaximumImagePixels = LocalAiRuntimePolicy.MaximumImagePixels,
                    MaximumAudioSeconds = LocalAiRuntimePolicy.MaximumAudioSeconds,
                    MinimumAudioBytesPerSecond = LocalAiRuntimePolicy.MinimumAudioBytesPerSecond,
                    CacheModels = LocalAiRuntimePolicy.CacheModels,
                    UserConfirmed = true
                }, userConfirmed: true).ConfigureAwait(false);
                LocalAiStatus = await LocalAiRuntime.GetStatusAsync().ConfigureAwait(false);
                LocalAiWhisperVariant = LocalAiRuntimePolicy.DefaultWhisperModel;
                LocalAiStatusText = LocalAiRuntimePolicy.RestartRequired
                    ? $"Runtime policy saved. Restart required: {LocalAiRuntimePolicy.RestartReason}"
                    : "Runtime policy saved and available to LocalGPT users and AI-team DXFunctions.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Saving Local AI runtime policy failed with {ExceptionType}; prompt text, values and paths were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Discovers local AI python for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task DiscoverLocalAiPythonAsync()
        {
            try
            {
                LocalAiBusy = true;
                LocalAiOperation = "environment";
                LocalAiStatusText = "Discovering Python runtimes from LocalGPT toolchain knowledge...";
                LocalAiPythonCandidates = await LocalAiRuntime.DiscoverPythonAsync().ConfigureAwait(false);
                LocalAiStatusText = LocalAiPythonCandidates.Count == 0
                    ? "No Python runtime with a usable executable was detected. Install Python, then run discovery again or use the Toolchains section to review search roots."
                    : $"Detected {LocalAiPythonCandidates.Count} Python runtime candidate(s). Select one with a resolved shared runtime library for Python.NET.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Python runtime discovery failed with {ExceptionType}; exception text and discovered paths were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = "Python runtime discovery failed. Review LocalGPT logs.";
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Performs select local AI python for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <param name="candidate">Candidate value supplied to the install operation and used when producing its result.</param>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task SelectLocalAiPythonAsync(PythonRuntimeCandidate candidate)
        {
            try
            {
                LocalAiBusy = true;
                LocalAiOperation = "environment";
                LocalAiStatusText = "Saving the Python runtime binding...";
                await LocalAiRuntime.ConfigurePythonAsync(candidate);
                await LoadLocalAiRuntimeStateAsync();
                LocalAiStatusText = "Python runtime binding saved. Create the managed environment next. If Python.NET was already initialized with another runtime, restart LocalGPT before executing jobs.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Saving the Local AI Python binding failed with {ExceptionType}; exception text and runtime paths were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Creates local AI environment for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task CreateLocalAiEnvironmentAsync()
        {
            try
            {
                LocalAiBusy = true;
                var progress = ShowLocalAiProgress("environment");
                LocalAiStatusText = "Creating the managed Python environment and installing the reviewed core profile...";
                await LocalAiRuntime.CreateManagedEnvironmentAsync(userConfirmed: true, progress: progress);
                await LoadLocalAiRuntimeStateAsync();
                LocalAiStatusText = "Managed Python environment created. Install the PyTorch backend appropriate for this machine, then the image/video/speech profiles you need.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Creating the Local AI managed environment failed with {ExceptionType}; exception text, command output and paths were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Performs install local AI package profile for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <param name="profileKey">Profile key value supplied to the install operation and used when producing its result.</param>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task InstallLocalAiPackageProfileAsync(string profileKey)
        {
            try
            {
                LocalAiBusy = true;
                var progress = ShowLocalAiProgress($"package:{profileKey}");
                LocalAiStatusText = $"Installing Python package profile {profileKey}...";
                await LocalAiRuntime.InstallPackageProfileAsync(profileKey, userConfirmed: true, progress: progress);
                await LoadLocalAiRuntimeStateAsync();
                LocalAiStatusText = LocalAiStatus?.RestartRequired == true
                    ? $"Python package profile {profileKey} installed. Restart LocalGPT before using it."
                    : $"Python package profile {profileKey} installed.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Installing Local AI Python package profile {ProfileKey} failed with {ExceptionType}; exception text, package output and paths were omitted from logs.", profileKey, exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        private string? TrainingInterpreter;
        private string? TrainingBackend;
        private string? TrainingNextStep;
        private string? TrainingSchedule;
        private readonly string[] TrainingSettingOptions =
        [
            "ModelTrainingDefaultsJson", "ModelTrainingWorkerOptionsJson", "ModelTrainingAutoPreparationBackendsJson",
            "ModelTrainingPyTorchPackagesJson", "ModelTrainingMlxPackagesJson"
        ];
        private string TrainingSettingKey = "ModelTrainingDefaultsJson";
        private string? TrainingSettingJson;
        private string? TrainingSettingStatus;

        private void LoadTrainingSetting(string key)
        {
            try
            {
                if (!TrainingSettingOptions.Contains(key))
                    return;

                TrainingSettingKey = key;
                TrainingSettingJson = TrainingRuntimePolicy.GetString(key);
                TrainingSettingStatus = null;
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                Logger.LogError("Install.LoadTrainingSetting failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        private async Task SaveTrainingSettingAsync()
        {
            if (LocalAiBusy || string.IsNullOrWhiteSpace(TrainingSettingJson))
                return;

            LocalAiBusy = true;
            try
            {
                using var document = JsonDocument.Parse(TrainingSettingJson);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    throw new JsonException("Enter a JSON object.");

                switch (TrainingSettingKey)
                {
                    case "ModelTrainingWorkerOptionsJson":
                        document.RootElement.Deserialize<Dictionary<string, bool>>();
                        break;
                    case "ModelTrainingAutoPreparationBackendsJson":
                        document.RootElement.Deserialize<Dictionary<string, string>>();
                        break;
                    case "ModelTrainingPyTorchPackagesJson":
                    case "ModelTrainingMlxPackagesJson":
                        if (!document.RootElement.TryGetProperty("packages", out var packages)
                            || packages.ValueKind != JsonValueKind.Array
                            || packages.EnumerateArray().Any(package => package.ValueKind != JsonValueKind.String))
                            throw new JsonException("Enter a packages array of Python package specifications.");
                        break;
                }

                await TrainingVariables.SetAsync(TrainingSettingKey, TrainingSettingJson);
                await Task.Run(() => TrainingRuntimePolicy.Reload());
                TrainingSettingStatus = "LoRA setting saved.";
            }
            catch (JsonException exception)
            {
                TrainingSettingStatus = exception.Message;
            }
            catch (Exception exception)
            {
                Logger.LogWarning(exception, "Saving LoRA runtime setting {SettingKey} failed.", TrainingSettingKey);
                TrainingSettingStatus = "The LoRA setting could not be applied.";
            }
            finally
            {
                LocalAiBusy = false;
            }
        }

        private async Task CheckLocalAiTrainingAsync(bool prepare)
        {
            if (LocalAiBusy)
                return;

            try
            {
                LocalAiBusy = true;
                var progress = ShowLocalAiProgress("training");
                LocalAiStatusText = prepare ? "Preparing LoRA training…" : "Checking LoRA training readiness…";
                TrainingInterpreter = TrainingBackend = TrainingNextStep = TrainingSchedule = null;
                var result = prepare
                    ? await ModelTraining.PrepareAsync(userConfirmed: true, progress)
                    : await ModelTraining.ProbeAsync(null, null);
                if (prepare)
                    await LoadLocalAiRuntimeStateAsync();
                using var document = JsonDocument.Parse(result);
                var probe = document.RootElement;
                var readiness = probe.GetProperty("training_readiness");
                TrainingInterpreter = $"{probe.GetProperty("python_source").GetString()} · {probe.GetProperty("python_executable").GetString()}";
                TrainingBackend = probe.GetProperty("backend").GetString();
                if (probe.TryGetProperty("configured_schedule", out var schedule))
                    TrainingSchedule = schedule.GetString();
                var ready = readiness.GetProperty("ready").GetBoolean();
                LocalAiStatusText = ready ? "LoRA training APIs are available." : readiness.GetProperty("problem").GetString() ?? string.Empty;
                if (readiness.TryGetProperty("remedy", out var remedy))
                    TrainingNextStep = remedy.GetString();
                else if (TrainingBackend == "cpu")
                    TrainingNextStep = "Only CPU training is available. The training configuration must explicitly allow CPU, or install the PyTorch build for your GPU.";
            }
            catch (Exception exception)
            {
                Logger.LogWarning("Checking LoRA readiness failed with {ExceptionType}.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged);
            }
        }

        /// <summary>
        /// Performs probe local AI runtime for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task ProbeLocalAiRuntimeAsync()
        {
            try
            {
                LocalAiBusy = true;
                LocalAiStatus = await LocalAiRuntime.ProbeAsync().ConfigureAwait(false);
                LocalAiStatusText = LocalAiStatus.Message;
            }
            catch (Exception exception)
            {
                Logger.LogError("Local AI runtime probe failed with {ExceptionType}; exception text and runtime paths were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Performs clear local AI model cache for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task ClearLocalAiModelCacheAsync()
        {
            try
            {
                LocalAiBusy = true;
                await LocalAiRuntime.ClearModelCacheAsync().ConfigureAwait(false);
                LocalAiStatusText = "Cached specialized model pipelines unloaded. Installed snapshots and published artifacts were kept.";
                LocalAiStatus = await LocalAiRuntime.GetStatusAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Logger.LogError("Clearing the Local AI model cache failed with {ExceptionType}; exception text was omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Performs download known local AI source for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <param name="sourceKey">Source key value supplied to the install operation and used when producing its result.</param>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task DownloadKnownLocalAiSourceAsync(string sourceKey)
        {
            try
            {
                LocalAiBusy = true;
                LocalAiOperation = $"source:{sourceKey}";
                LocalAiStatusText = "Downloading reviewed upstream AI source directly over HTTPS...";
                var result = await LocalAiAcquisition.DownloadSourceAsync(sourceKey, userConfirmed: true).ConfigureAwait(false);
                LocalAiStatusText = $"Reviewed source downloaded: {result.Bytes:N0} bytes, SHA-256 {result.Sha256}.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Downloading a reviewed local AI source failed with {ExceptionType}; source identity, URL and path were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Performs install known local AI model for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <param name="sourceKey">Source key value supplied to the install operation and used when producing its result.</param>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task InstallKnownLocalAiModelAsync(string sourceKey)
        {
            try
            {
                LocalAiBusy = true;
                var progress = ShowLocalAiProgress($"source:{sourceKey}");
                LocalAiStatusText = "Installing reviewed upstream source and real model weights through the managed Python environment...";
                await LocalAiAcquisition.InstallKnownModelAsync(new LocalAiKnownModelInstallRequest
                {
                    SourceKey = sourceKey,
                    Variant = sourceKey.Equals("openai-whisper", StringComparison.OrdinalIgnoreCase) ? LocalAiWhisperVariant : string.Empty,
                    UserConfirmed = true
                }, progress: progress);
                LocalAiInstalledModels = LocalAiRuntime.GetInstalledModels();
                LocalAiStatusText = "Known local-AI model installed and registered for its bounded DXFunction capability.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Installing a reviewed direct local AI model failed with {ExceptionType}; source, model identity and paths were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Searches hugging face for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task SearchHuggingFaceAsync()
        {
            try
            {
                LocalAiBusy = true;
                LocalAiOperation = "hub";
                LocalAiSearchResults = [];
                LocalAiResultCapability = LocalAiSearchCapability;
                LocalAiStatusText = "Searching Hugging Face model metadata...";
                LocalAiSearchResults = await HuggingFaceCatalog.SearchAsync(new HuggingFaceModelSearchRequest
                {
                    Query = LocalAiSearchQuery,
                    Capability = LocalAiResultCapability,
                    Limit = 24,
                    Sort = LocalAiSearchSort
                }).ConfigureAwait(false);
                LocalAiStatusText = LocalAiSearchResults.Count == 0
                    ? "No models match this search. Try a different name or capability."
                    : $"Found {LocalAiSearchResults.Count} model metadata results.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Hugging Face model metadata search failed with {ExceptionType}; exception text, query and credentials were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = "Hugging Face model search failed. Review LocalGPT logs.";
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }


        /// <summary>
        /// Loads recent liked hugging face for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task LoadRecentLikedHuggingFaceAsync()
        {
            try
            {
                LocalAiBusy = true;
                LocalAiOperation = "hub";
                LocalAiSearchResults = [];
                LocalAiResultCapability = LocalAiSearchCapability;
                LocalAiSearchSort = HuggingFaceModelSort.RecentLiked;
                LocalAiStatusText = "Loading recently updated, highly liked Hugging Face models in the selected capability category...";
                LocalAiSearchResults = await HuggingFaceCatalog.SearchAsync(new HuggingFaceModelSearchRequest
                {
                    Query = LocalAiSearchQuery,
                    Capability = LocalAiResultCapability,
                    Limit = 24,
                    Sort = HuggingFaceModelSort.RecentLiked,
                    RecentWindowDays = 30
                }).ConfigureAwait(false);
                LocalAiStatusText = LocalAiSearchResults.Count == 0
                    ? "No recent or liked models match this search."
                    : $"Loaded {LocalAiSearchResults.Count} model metadata results.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Loading recent liked Hugging Face models failed with {ExceptionType}; query, credentials and model identities were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = "Hugging Face recent/liked model lookup failed. Review LocalGPT logs.";
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Performs install hugging face model for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <param name="model">Model value supplied to the install operation and used when producing its result.</param>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task InstallHuggingFaceModelAsync(HuggingFaceModelSearchResult model)
        {
            var capabilities = GetLocalAiInstallCapabilities(model);
            if (LocalAiBusy || LocalAiStatus?.VirtualEnvironmentExists != true)
                return;
            var snapshotOnly = capabilities.Count == 0;

            try
            {
                LocalAiBusy = true;
                var progress = ShowLocalAiProgress("hub");
                LocalAiStatusText = $"Starting snapshot installation for {model.ModelId}...";
                await LocalAiRuntime.InstallModelAsync(new LocalAiModelInstallRequest
                {
                    ModelId = model.ModelId,
                    Revision = model.Revision,
                    Capabilities = capabilities.ToList(),
                    SnapshotOnly = snapshotOnly,
                    TrustRemoteCode = !snapshotOnly && LocalAiTrustRemoteCode,
                    RequiresAuthentication = model.IsPrivate || model.IsGated
                }, userConfirmed: true, progress: progress);
                LocalAiInstalledModels = LocalAiRuntime.GetInstalledModels();
                LocalAiStatusText = snapshotOnly
                    ? "Model files installed. Choose this installation in Toolchains → Runtime extensions to connect your adapter."
                    : "Model snapshot installed and verified for the selected capabilities.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Installing a Hugging Face model snapshot failed with {ExceptionType}; exception text, model identity, credentials and paths were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Removes local AI model for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <param name="installationId">Identifier of the installation to use for this operation.</param>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task RemoveLocalAiModelAsync(string installationId)
        {
            try
            {
                LocalAiBusy = true;
                await LocalAiRuntime.RemoveModelAsync(installationId, userConfirmed: true).ConfigureAwait(false);
                LocalAiInstalledModels = LocalAiRuntime.GetInstalledModels();
                LocalAiStatusText = "Managed specialized model removed.";
            }
            catch (Exception exception)
            {
                Logger.LogError("Removing a Local AI model failed with {ExceptionType}; exception text, model identity and paths were omitted from logs.", exception.GetType().Name);
                LocalAiStatusText = exception.Message;
            }
            finally
            {
                LocalAiBusy = false;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Determines whether install local AI model for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
        /// </summary>
        /// <param name="model">Model value supplied to the install operation and used when producing its result.</param>
        /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
        private IReadOnlyList<LocalAiCapability> GetLocalAiInstallCapabilities(HuggingFaceModelSearchResult model)
        {
            try
            {
                if (LocalAiSnapshotOnly)
                    return [];
                if (LocalAiRuntime.SupportsModelCapability(LocalAiManualCapability))
                    return [LocalAiManualCapability];

                if (LocalAiRuntime.SupportsModelCapability(LocalAiResultCapability) && model.Capabilities.Contains(LocalAiResultCapability))
                    return [LocalAiResultCapability];

                return model.Capabilities.Where(LocalAiRuntime.SupportsModelCapability).Distinct().ToArray();
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                Logger.LogError("Install.GetLocalAiInstallCapabilities failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

    }
}
