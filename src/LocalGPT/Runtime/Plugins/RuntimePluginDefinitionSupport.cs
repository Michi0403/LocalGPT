using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Runtime.Plugins;

/// <summary>Provides deterministic validation and copying helpers for persisted runtime-extension definitions.</summary>
/// <param name="runtimePolicy">Local gpt runtime policy data service dependency used by the runtime plugin definition support workflow to provide the corresponding application capability.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
public sealed class RuntimePluginDefinitionSupport(ILogger<RuntimePluginDefinitionSupport> diagnosticLogger, ILocalGptRuntimePolicyDataService runtimePolicy)
{
    public const string ModelInstallationProperty = "x-localgpt-model-installation-id";
    internal const string WebAssemblyContentProperty = "x-localgpt-wasm-content";
    internal const string ManagedContentProperty = "x-localgpt-managed-content";
    internal const int MaximumManagedPackageBytes = 16 * 1024 * 1024;
    internal const string GeneratedAssemblyName = "LocalGptUserRuntimePlugin.dll";

    /// <summary>
    /// Normalizes and validate for <see cref="RuntimePluginDefinitionSupport"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin definition support workflow.
    /// </summary>
    /// <param name="definition">Definition to normalize and validate.</param>
    public void NormalizeAndValidate(RuntimePluginDefinition definition)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(definition);
            definition.Name = BoundRequired(definition.Name, 200, "Plugin name");
            definition.FunctionName = BoundRequired(definition.FunctionName, 120, "Function name").ToLowerInvariant();
            if (!definition.FunctionName.StartsWith("plugin.", StringComparison.Ordinal) || definition.FunctionName.Any(ch => !(char.IsLower(ch) || char.IsDigit(ch) || ch is '.' or '-' or '_')))
                throw new ArgumentException("Runtime extension function names must use the plugin.* namespace and lowercase letters, digits, dot, dash, or underscore.");
            definition.Purpose = BoundRequired(definition.Purpose, 2000, "Purpose");
            definition.SafetyNotes = Bound(definition.SafetyNotes, 2000);
            definition.ParameterSchemaJson = string.IsNullOrWhiteSpace(definition.ParameterSchemaJson) ? "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":true}" : definition.ParameterSchemaJson.Trim();
            using var schema = JsonDocument.Parse(definition.ParameterSchemaJson);
            if (schema.RootElement.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("Parameter schema must be a JSON object.");
            if (schema.RootElement.TryGetProperty(WebAssemblyContentProperty, out _) ||
                schema.RootElement.TryGetProperty(ManagedContentProperty, out _))
                throw new ArgumentException("Plugin content bindings are managed by LocalGPT.");
            if (definition.Kind == RuntimePluginKind.HyperlightWebAssembly)
            {
                if (schema.RootElement.TryGetProperty(ModelInstallationProperty, out _))
                    throw new ArgumentException("Hyperlight WebAssembly plugins cannot receive host model paths.");
                if (!schema.RootElement.TryGetProperty("type", out var type) ||
                    type.ValueKind != JsonValueKind.String || type.GetString() != "object")
                    throw new ArgumentException("WebAssembly parameters require a JSON schema with type object.");
                if (Encoding.UTF8.GetByteCount(definition.SourceCode ?? string.Empty) > HyperlightWebAssemblyPluginHost.MaximumTextBytes)
                    throw new ArgumentException("WebAssembly text exceeds 64 KiB.");
                if ((string.IsNullOrWhiteSpace(definition.SourceCode) || !string.IsNullOrEmpty(definition.PackagePayloadBase64)) &&
                    !TryReadWebAssemblyModule(definition.PackagePayloadBase64, out _))
                    throw new ArgumentException("Supply WAT source or a WebAssembly module up to 40 KiB.");

                definition.SourceCode ??= string.Empty;
                definition.IsReadOnly = false;
                definition.RequiresHumanConfirmation = true;
                definition.SupportsAutomaticInvocation = false;
                definition.CompilerInstallationId = null;
                definition.EntryAssemblyName = string.Empty;
                definition.EntryTypeName = string.Empty;
            }
            if (schema.RootElement.TryGetProperty(ModelInstallationProperty, out var modelId) &&
                (modelId.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(modelId.GetString())
                    || !definition.RequiresHumanConfirmation || definition.SupportsAutomaticInvocation || definition.IsReadOnly))
                throw new ArgumentException("A runtime extension using an installed model must be a confirmed, non-automatic operation.");
            if (definition.Kind is RuntimePluginKind.CSharpScript or RuntimePluginKind.JavaScript or RuntimePluginKind.Python && string.IsNullOrWhiteSpace(definition.SourceCode))
                throw new ArgumentException("Script source is required.");
            definition.EntryAssemblyName = Bound(definition.EntryAssemblyName, 260);
            definition.EntryTypeName = Bound(definition.EntryTypeName, 500);
            if (definition.Kind == RuntimePluginKind.CompiledAssembly)
            {
                if (!schema.RootElement.TryGetProperty("type", out var type) ||
                    type.ValueKind != JsonValueKind.String || type.GetString() != "object")
                    throw new ArgumentException("Managed plugin parameters require a JSON schema with type object.");
                definition.SourceCode ??= string.Empty;
                definition.PackagePayloadBase64 ??= string.Empty;
                if (Encoding.UTF8.GetByteCount(definition.SourceCode) > 256 * 1024)
                    throw new ArgumentException("C# plugin source exceeds 256 KiB.");
                if (definition.PackagePayloadBase64.Length > (MaximumManagedPackageBytes + 2) / 3 * 4)
                    throw new ArgumentException("The ZIP package exceeds 16 MiB.");
                if (definition.SourceCode.Length > 0 && definition.PackagePayloadBase64.Length == 0)
                    definition.EntryAssemblyName = GeneratedAssemblyName;
                if (!definition.EntryAssemblyName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                    definition.EntryAssemblyName.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-')) ||
                    string.IsNullOrWhiteSpace(definition.EntryTypeName))
                    throw new ArgumentException("Supply an entry assembly filename and a complete entry type name.");
                definition.RequiresHumanConfirmation = true;
                definition.SupportsAutomaticInvocation = false;
                definition.IsReadOnly = false;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.NormalizeAndValidate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Computes the deterministic content hash used to invalidate previously loaded executable material.</summary>
    /// <param name="definition">Definition whose executable content is hashed.</param>
    /// <returns>Lowercase SHA-256 content hash.</returns>
    public string HashContent(RuntimePluginDefinition definition)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(definition);
            var value = $"{definition.Kind}\n{definition.SourceCode}\n{definition.PackagePayloadBase64}\n{definition.EntryAssemblyName}\n{definition.EntryTypeName}";
            if (ReadModelInstallationId(definition.ParameterSchemaJson) is { } installationId)
                value += $"\n{ModelInstallationProperty}={installationId}";
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.HashContent failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string GetInvocationSchema(RuntimePluginDefinition definition)
    {
        try
        {
            if (definition.Kind is not (RuntimePluginKind.HyperlightWebAssembly or RuntimePluginKind.CompiledAssembly))
                return definition.ParameterSchemaJson;

            var schema = JsonNode.Parse(definition.ParameterSchemaJson)!.AsObject();
            var binding = definition.Kind == RuntimePluginKind.HyperlightWebAssembly ? WebAssemblyContentProperty : ManagedContentProperty;
            schema[binding] = definition.ContentHash;
            return schema.ToJsonString();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.GetInvocationSchema failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool TryReadWebAssemblyModule(string? payload, out byte[] module)
    {
        try
        {
            const int maximumBytes = HyperlightWebAssemblyPluginHost.MaximumModuleBytes;
            module = [];
            if (string.IsNullOrEmpty(payload) || payload.Length > (maximumBytes + 2) / 3 * 4)
                return false;
            ReadOnlySpan<byte> header = [0, 97, 115, 109, 1, 0, 0, 0];
            var buffer = new byte[payload.Length / 4 * 3];
            if (!Convert.TryFromBase64String(payload, buffer, out var length) || length > maximumBytes ||
                !buffer.AsSpan(0, length).StartsWith(header) ||
                !string.Equals(Convert.ToBase64String(buffer.AsSpan(0, length)), payload, StringComparison.Ordinal))
                return false;

            module = buffer[..length];
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.TryReadWebAssemblyModule failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool HasWebAssemblyContentBinding(string? parameterSchema)
    {
        try
        {
            return HasContentBinding(parameterSchema, WebAssemblyContentProperty);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.HasWebAssemblyContentBinding failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool HasManagedContentBinding(string? parameterSchema)
    {
        try
        {
            return HasContentBinding(parameterSchema, ManagedContentProperty);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.HasManagedContentBinding failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool HasContentBinding(string? parameterSchema, string propertyName)
    {
        try
        {
            if (string.IsNullOrEmpty(parameterSchema))
                return false;
            using var schema = JsonDocument.Parse(parameterSchema);
            return schema.RootElement.ValueKind == JsonValueKind.Object &&
                   schema.RootElement.TryGetProperty(propertyName, out _);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.HasContentBinding failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Reads the installed model binding from the saved parameter schema.</summary>
    /// <param name="parameterSchema">Saved extension parameter schema.</param>
    /// <returns>The model installation ID, when assigned.</returns>
    public string? ReadModelInstallationId(string? parameterSchema)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameterSchema))
                return null;

            using var schema = JsonDocument.Parse(parameterSchema);
            return schema.RootElement.ValueKind == JsonValueKind.Object &&
                   schema.RootElement.TryGetProperty(ModelInstallationProperty, out var id) &&
                   id.ValueKind == JsonValueKind.String
                ? id.GetString()
                : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.ReadModelInstallationId failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Creates a detached copy suitable for runtime caches and UI editing.</summary>
    /// <param name="source">Source definition.</param>
    /// <returns>Detached copy.</returns>
    public RuntimePluginDefinition Clone(RuntimePluginDefinition source)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(source);
            var clone = new RuntimePluginDefinition();
            CopyEditable(source, clone);
            clone.Id = source.Id;
            clone.CreatedAtUtc = source.CreatedAtUtc;
            clone.UpdatedAtUtc = source.UpdatedAtUtc;
            clone.ContentHash = source.ContentHash;
            clone.LastBuildStatus = source.LastBuildStatus;
            clone.LastBuildMessage = source.LastBuildMessage;
            clone.LastLoadedAtUtc = source.LastLoadedAtUtc;
            clone.PackageSignature = source.PackageSignature;
            return clone;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.Clone failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Copies user-editable runtime-extension values into an existing persistence row.</summary>
    /// <param name="source">Source values.</param>
    /// <param name="target">Persistence target.</param>
    public void CopyEditable(RuntimePluginDefinition source, RuntimePluginDefinition target)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(target);
            target.Name = source.Name;
            target.FunctionName = source.FunctionName;
            target.Purpose = source.Purpose;
            target.SafetyNotes = source.SafetyNotes;
            target.ParameterSchemaJson = source.ParameterSchemaJson;
            target.Kind = source.Kind;
            target.SourceCode = source.SourceCode;
            target.PackagePayloadBase64 = source.PackagePayloadBase64;
            target.EntryAssemblyName = source.EntryAssemblyName;
            target.EntryTypeName = source.EntryTypeName;
            target.CompilerInstallationId = source.CompilerInstallationId;
            target.IsEnabled = source.IsEnabled;
            target.AvailableToAi = source.AvailableToAi;
            target.IsReadOnly = source.IsReadOnly;
            target.RequiresHumanConfirmation = source.RequiresHumanConfirmation;
            target.SupportsAutomaticInvocation = source.SupportsAutomaticInvocation;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.CopyEditable failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Formats plain runtime-extension source as one HTML code block for the DevExpress HTML editor.</summary>
    /// <param name="source">Plain C# or JavaScript source.</param>
    /// <returns>HTML markup whose code text is safely encoded and whitespace-preserving.</returns>
    public string ToEditorMarkup(string? source)
    {
        try
        {
            var encoded = WebUtility.HtmlEncode(source ?? string.Empty);
            return $"<pre class=\"localgpt-runtime-source\"><code>{encoded}</code></pre>";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.ToEditorMarkup failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Extracts plain executable source from DevExpress HTML-editor markup without persisting formatting tags.</summary>
    /// <param name="markup">HTML markup produced by the runtime-extension editor.</param>
    /// <returns>Decoded plain source suitable for compilation or JavaScript execution.</returns>
    public string FromEditorMarkup(string? markup)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(markup))
                return string.Empty;

            var normalized = markup.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            normalized = runtimePolicy.GetPattern("runtime.html.break-tag").Replace(normalized, "\n");
            normalized = runtimePolicy.GetPattern("runtime.html.block-end-tag").Replace(normalized, "\n");
            normalized = runtimePolicy.GetPattern("runtime.html.tag").Replace(normalized, string.Empty);
            normalized = WebUtility.HtmlDecode(normalized).Replace('\u00a0', ' ');
            if (normalized.EndsWith('\n'))
                normalized = normalized[..^1];
            return normalized;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.FromEditorMarkup failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Bounds a persisted string without changing its semantic content.</summary>
    /// <param name="value">Optional source value.</param>
    /// <param name="maximum">Maximum retained character count.</param>
    /// <returns>Bounded string.</returns>
    public string Bound(string? value, int maximum)
    {
        try
        {
            var normalized = value ?? string.Empty;
            return normalized.Length <= maximum ? normalized : normalized[..maximum];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.Bound failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs bound required for <see cref="RuntimePluginDefinitionSupport"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin definition support workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the runtime plugin definition support operation and used when producing its result.</param>
    /// <param name="maximum">Maximum value supplied to the runtime plugin definition support operation and used when producing its result.</param>
    /// <param name="label">Label value supplied to the runtime plugin definition support operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BoundRequired(string? value, int maximum, string label)
    {
        try
        {
            var normalized = value?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(normalized))
                throw new ArgumentException($"{label} is required.");
            return Bound(normalized, maximum);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginDefinitionSupport.BoundRequired failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
