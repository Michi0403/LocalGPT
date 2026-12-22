using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Lists the SSH profiles available to an approved operation.</summary>
internal sealed class SshProfilesFunction(ILogger<SshProfilesFunction> diagnosticLogger, IManagedSshService service, IDxAiFunctionJsonService json) : IDxAiFunctionHandler
{
    internal const string Name = "ssh.profiles";
    public DxaichatFunctionInfo Descriptor { get; } = new(Name, "GET", "/api/ssh/profiles",
        "List local SSH/SFTP aliases, policy limits and revisions.", "No parameters.",
        "Local configuration only. No addresses, credentials or network access.",
        IsReadOnly: true, SupportsDirectInvocation: true, SupportsAutomaticInvocation: true, Source: "DIHandler",
        ParameterSchemaJson: """{"type":"object","properties":{},"additionalProperties":false}""");

    public Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Task.FromResult(json.Success(service.Targets()));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshProfilesFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

internal abstract class ManagedSshFunction(ILogger<ManagedSshFunction> diagnosticLogger, IManagedSshService service, string name, string purpose, SshOperation operation)
    : IDxAiFunctionHandler, IRemoteDxOperation
{
    public DxaichatFunctionInfo Descriptor => new(name, "POST", "/api/dxai/functions/" + name + "/invoke",
        purpose, "Use an alias and exact revision from ssh.profiles. Transfers require one portable file name and its SHA-256.",
        "One Inbox decision per remote operation. No shell text, credentials, paths or replacement of existing files.",
        IsReadOnly: operation is SshOperation.Status or SshOperation.List, RequiresHumanConfirmation: true,
        SupportsDirectInvocation: true, SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true,
        Source: "DIHandler", ParameterSchemaJson: Schema(operation));

    private string Schema(SshOperation operation)
    {
        try
        {
            var fields = new Dictionary<string, object>
            {
                ["profile"] = new { type = "string", minLength = 1, maxLength = 48 },
                ["revision"] = new { type = "string", minLength = 64, maxLength = 64 }
            };
            if (operation == SshOperation.Status)
                fields["check"] = new { type = "string", @enum = new[] { "nginx", "apache2", "plesk" } };
            if (operation is SshOperation.Upload or SshOperation.Download)
                fields["file"] = new { type = "string", minLength = 1, maxLength = 144 };
            if (operation is SshOperation.Upload or SshOperation.Download or SshOperation.SelectSite)
                fields["sha256"] = new { type = "string", minLength = 64, maxLength = 64 };
            return JsonSerializer.Serialize(new { type = "object", properties = fields, required = fields.Keys, additionalProperties = false });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ManagedSshFunction.Schema failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    string IRemoteDxOperation.InvalidPlan => "Use an enabled operation, exact alias and current revision from ssh.profiles. Check the file name and SHA-256.";

    PreparedRemoteCall? IRemoteDxOperation.PrepareRemote(JsonElement parameters)
    {
        try
        {
            return Prepare(parameters) is { } plan ? new(token => DispatchAsync(plan, token)) : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ManagedSshFunction.PrepareRemote failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal SshOperationPlan? Prepare(JsonElement parameters)
    {
        try
        {
            if (parameters.ValueKind != JsonValueKind.Object) return null;
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in parameters.EnumerateObject())
            {
                if (item.Name is not ("profile" or "revision" or "check" or "file" or "sha256") ||
                    item.Value.ValueKind != JsonValueKind.String || !values.TryAdd(item.Name, item.Value.GetString()!))
                    return null;
            }
            return values.TryGetValue("profile", out var alias) && values.TryGetValue("revision", out var revision)
                ? service.Prepare(operation, alias, revision, values.GetValueOrDefault("check"),
                    values.GetValueOrDefault("file"), values.GetValueOrDefault("sha256")) : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ManagedSshFunction.Prepare failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Only the registry owns the consumed approval and the immutable plan it reviewed.
    public Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Task.FromResult(new DxAiFunctionInvocationResult { Status = "ApprovalRequired", Error = "Use the DX function approval dispatcher." });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ManagedSshFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<DxAiFunctionInvocationResult> DispatchAsync(SshOperationPlan plan, CancellationToken token)
    {
        try
        {
            var value = await service.ExecuteAsync(plan, token).ConfigureAwait(false);
            if (value is SshStatus { ExitStatus: not 0 })
                return new() { Status = "RemoteCheckFailed", Value = value, Error = "The remote command did not report success." };
            return new() { Status = "Completed", Succeeded = true, Value = value };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw new OperationCanceledException(token); }
        catch (Exception)
        {
            diagnosticLogger.LogDebug("ManagedSshFunction.DispatchAsync handled an exception.");

            // SSH.NET exceptions can contain hosts, paths and remote banners.
            return new() { Status = "RemoteOperationFailed", Error = "Check the profile, pin, permissions, staged file and checksum. Verify remote state before retrying." };
        }
    }
}

internal sealed class SshStatusFunction(ILogger<SshStatusFunction> logger, IManagedSshService service)
    : ManagedSshFunction(logger, service, "ssh.server.status", "Check Ubuntu nginx or apache2 service activity or the Plesk CLI.", SshOperation.Status);

internal sealed class SshReloadFunction(ILogger<SshReloadFunction> logger, IManagedSshService service)
    : ManagedSshFunction(logger, service, "ssh.nginx.reload", "Validate the nginx configuration and reload nginx only if valid.", SshOperation.ReloadNginx);

internal sealed class SshSiteSelectFunction(ILogger<SshSiteSelectFunction> logger, IManagedSshService service)
    : ManagedSshFunction(logger, service, "ssh.site.select", "Select an independently approved site package by SHA-256. A previous approved digest selects that release for rollback. Verify restart and public health separately.", SshOperation.SelectSite);

internal sealed class SftpListFunction(ILogger<SftpListFunction> logger, IManagedSshService service)
    : ManagedSshFunction(logger, service, "sftp.list", "List regular files in the server staging folder.", SshOperation.List);

internal sealed class SftpUploadFunction(ILogger<SftpUploadFunction> logger, IManagedSshService service)
    : ManagedSshFunction(logger, service, "sftp.upload", "Upload and verify one file from the local outbox to server staging.", SshOperation.Upload);

internal sealed class SftpDownloadFunction(ILogger<SftpDownloadFunction> logger, IManagedSshService service)
    : ManagedSshFunction(logger, service, "sftp.download", "Download and verify one server staging file in the local inbox.", SshOperation.Download);
