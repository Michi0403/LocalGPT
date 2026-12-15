using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

internal sealed class SshProfilesFunction(IManagedSshService service, IDxAiFunctionJsonService json) : IDxAiFunctionHandler
{
    internal const string Name = "ssh.profiles";
    public DxaichatFunctionInfo Descriptor { get; } = new(Name, "GET", "/api/ssh/profiles",
        "List local SSH/SFTP aliases, policy limits and revisions.", "No parameters.",
        "Local configuration only. No addresses, credentials or network access.",
        IsReadOnly: true, SupportsDirectInvocation: true, SupportsAutomaticInvocation: true, Source: "DIHandler",
        ParameterSchemaJson: """{"type":"object","properties":{},"additionalProperties":false}""");

    public Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(json.Success(service.Targets()));
}

internal abstract class ManagedSshFunction(IManagedSshService service, string name, string purpose, SshOperation operation)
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

    string IRemoteDxOperation.InvalidPlan => "Use an enabled operation, exact alias and current revision from ssh.profiles. Check the file name and SHA-256.";

    PreparedRemoteCall? IRemoteDxOperation.PrepareRemote(JsonElement parameters) =>
        Prepare(parameters) is { } plan ? new(token => DispatchAsync(plan, token)) : null;

    internal SshOperationPlan? Prepare(JsonElement parameters)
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

    // Only the registry owns the consumed approval and the immutable plan it reviewed.
    public Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new DxAiFunctionInvocationResult { Status = "ApprovalRequired", Error = "Use the DX function approval dispatcher." });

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
            // SSH.NET exceptions can contain hosts, paths and remote banners.
            return new() { Status = "RemoteOperationFailed", Error = "Check the profile, pin, permissions, staged file and checksum. Verify remote state before retrying." };
        }
    }
}

internal sealed class SshStatusFunction(IManagedSshService service)
    : ManagedSshFunction(service, "ssh.server.status", "Check Ubuntu nginx or apache2 service activity or the Plesk CLI.", SshOperation.Status);

internal sealed class SshReloadFunction(IManagedSshService service)
    : ManagedSshFunction(service, "ssh.nginx.reload", "Validate the nginx configuration and reload nginx only if valid.", SshOperation.ReloadNginx);

internal sealed class SshSiteSelectFunction(IManagedSshService service)
    : ManagedSshFunction(service, "ssh.site.select", "Select an independently approved site package by SHA-256. A previous approved digest selects that release for rollback. Verify restart and public health separately.", SshOperation.SelectSite);

internal sealed class SftpListFunction(IManagedSshService service)
    : ManagedSshFunction(service, "sftp.list", "List regular files in the server staging folder.", SshOperation.List);

internal sealed class SftpUploadFunction(IManagedSshService service)
    : ManagedSshFunction(service, "sftp.upload", "Upload and verify one file from the local outbox to server staging.", SshOperation.Upload);

internal sealed class SftpDownloadFunction(IManagedSshService service)
    : ManagedSshFunction(service, "sftp.download", "Download and verify one server staging file in the local inbox.", SshOperation.Download);
