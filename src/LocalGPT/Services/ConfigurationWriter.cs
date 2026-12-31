using LocalGPT.Interfaces;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Services
{
    /// <summary>
    /// Represents a configuration application type, grouping the state and behavior that belong to that domain concept.
    /// </summary>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="jsonText">Json text service dependency used by the configuration workflow to provide the corresponding application capability.</param>
    /// <param name="platform">Creates new settings files with owner-only access on Unix.</param>
    public sealed class ConfigurationWriter(ILogger<ConfigurationWriter> logger, IJsonTextService jsonText,
        IPlatformRuntimeService platform) : IConfigurationWriter
    {
        /// <summary>
        /// Performs save for <see cref="ConfigurationWriter"/>, keeping the operation consistent with the state and invariants of the surrounding configuration workflow.
        /// </summary>
        /// <param name="root">Root value supplied to the configuration operation and used when producing its result.</param>
        /// <param name="ct">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>A task that completes when the operation has finished.</returns>
        public async Task SaveAsync(BusinessObjects.ConfigurationRoot root, CancellationToken ct = default)
        {
            try
            {
                var directory = LocalGptApplicationDataPaths.ResolveUserRoot();
                Directory.CreateDirectory(directory);
                var file = LocalGptApplicationDataPaths.ResolveUserPath("appsettings.user.json");
                var serializerOptions = new JsonSerializerOptions { WriteIndented = true };
                JsonObject settings;

                if (File.Exists(file))
                {
                    var readStream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    await using var configuredReadStreamAsyncDisposal = readStream.ConfigureAwait(false);
                    settings = await JsonNode.ParseAsync(readStream, cancellationToken: ct).ConfigureAwait(false) as JsonObject ?? new JsonObject();
                }
                else
                {
                    settings = new JsonObject();
                }

                SetSection(settings, nameof(root.LoggingCore), root.LoggingCore, serializerOptions);
                SetSection(settings, nameof(root.PythonCore), root.PythonCore, serializerOptions);
                SetSection(settings, nameof(root.ToolchainEnvironment), root.ToolchainEnvironment, serializerOptions);
                SetSection(settings, nameof(root.ConnectionStringsCore), root.ConnectionStringsCore, serializerOptions);
                SetSection(settings, nameof(root.AICore), root.AICore, serializerOptions);
                SetSection(settings, nameof(root.LocalGPT), root.LocalGPT, serializerOptions);

                await ReplaceSettingsAsync(file, jsonText.SerializeNode(settings, serializerOptions), ct).ConfigureAwait(false);
                logger.LogInformation("Saved durable LocalGPT user configuration.");
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError("Could not save LocalGPT user configuration ({Type}).", exception.GetType().Name);
                throw;
            }
        }

        /// <summary>Write a private sibling before replacing the settings file. A rename retains the new file's mode.</summary>
        /// <param name="file">Full destination path in an existing directory.</param>
        /// <param name="contents">Serialized settings, which may contain secrets.</param>
        /// <param name="ct">Cancellation before publication leaves the previous settings in place.</param>
        /// <returns>Completion after closing and publishing the replacement.</returns>
        internal async Task ReplaceSettingsAsync(string file, string contents, CancellationToken ct)
        {
            string? owned = null;
            try
            {
                var sibling = $"{file}.{Guid.NewGuid():N}.tmp";
                var stream = platform.CreatePrivateFile(sibling, executable: false);
                owned = sibling;
                await using (stream.ConfigureAwait(false))
                {
                    await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(contents), ct).ConfigureAwait(false);
                }
                ct.ThrowIfCancellationRequested();
                File.Move(sibling, file, overwrite: true);
                owned = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError("Private settings replacement failed ({Type}).", ex.GetType().Name);
                throw;
            }
            finally
            {
                if (owned != null)
                {
                    try { File.Delete(owned); }
                    catch (Exception ex) { logger.LogWarning("Cannot remove partial settings ({Type}).", ex.GetType().Name); }
                }
            }
        }

        /// <summary>
        /// Sets section for <see cref="ConfigurationWriter"/>, keeping the operation consistent with the state and invariants of the surrounding configuration workflow.
        /// </summary>
        /// <typeparam name="T">Type used for t values handled by <see cref="ConfigurationWriter"/>.</typeparam>
        /// <param name="settings">Settings containing the caller-supplied values that control this operation.</param>
        /// <param name="sectionName">Section name value supplied to the configuration operation and used when producing its result.</param>
        /// <param name="value">Value value supplied to the configuration operation and used when producing its result.</param>
        /// <param name="serializerOptions">Serializer options value supplied to the configuration operation and used when producing its result.</param>
        private void SetSection<T>(
            JsonObject settings,
            string sectionName,
            T? value,
            JsonSerializerOptions serializerOptions)
        {
            try
            {
                if (value is null)
                    return;

                settings[sectionName] = JsonSerializer.SerializeToNode(value, serializerOptions);
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                logger.LogError("ConfigurationWriter.SetSection failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }
    }
}
