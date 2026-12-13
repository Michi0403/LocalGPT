using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace LocalGPT.Controller;

/// <summary>Routes SSH requests through the shared DX function policy and approval dispatcher.</summary>
/// <param name="functions">Audited DX function client.</param>
[ApiController]
[Route("api/ssh")]
public sealed class SshController(IDxAiFunctionServiceClient functions) : ControllerBase
{
    /// <summary>Read configured SSH aliases without connecting.</summary>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpGet("profiles")]
    public Task<DxAiFunctionInvocationResult> ProfilesAsync(CancellationToken token) =>
        functions.CallAsync("ssh.profiles", new { }, cancellationToken: token);

    /// <summary>Request one Ubuntu service or Plesk status check.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("server/status")]
    public Task<DxAiFunctionInvocationResult> StatusAsync([FromBody] JsonElement parameters, CancellationToken token) =>
        functions.CallAsync("ssh.server.status", parameters, cancellationToken: token);

    /// <summary>Select a previously staged and separately approved site build.</summary>
    /// <param name="parameters">The target revision and reviewed archive digest.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or selection result.</returns>
    [HttpPost("site/select")]
    public Task<DxAiFunctionInvocationResult> SelectSiteAsync([FromBody] JsonElement parameters, CancellationToken token) =>
        functions.CallAsync("ssh.site.select", parameters, cancellationToken: token);

    /// <summary>Request nginx validation and reload.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("nginx/reload")]
    public Task<DxAiFunctionInvocationResult> ReloadAsync([FromBody] JsonElement parameters, CancellationToken token) =>
        functions.CallAsync("ssh.nginx.reload", parameters, cancellationToken: token);
}

/// <summary>Routes SFTP requests through the shared DX function policy and approval dispatcher.</summary>
/// <param name="functions">Audited DX function client.</param>
[ApiController]
[Route("api/sftp")]
public sealed class SftpController(IDxAiFunctionServiceClient functions) : ControllerBase
{
    /// <summary>Request the staging directory listing.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("list")]
    public Task<DxAiFunctionInvocationResult> ListAsync([FromBody] JsonElement parameters, CancellationToken token) =>
        functions.CallAsync("sftp.list", parameters, cancellationToken: token);

    /// <summary>Request an integrity-checked upload to remote staging.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("upload")]
    public Task<DxAiFunctionInvocationResult> UploadAsync([FromBody] JsonElement parameters, CancellationToken token) =>
        functions.CallAsync("sftp.upload", parameters, cancellationToken: token);

    /// <summary>Request an integrity-checked download to the local inbox.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("download")]
    public Task<DxAiFunctionInvocationResult> DownloadAsync([FromBody] JsonElement parameters, CancellationToken token) =>
        functions.CallAsync("sftp.download", parameters, cancellationToken: token);
}
