using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace LocalGPT.Controller;

/// <summary>Routes SSH requests through the shared DX function policy and approval dispatcher.</summary>
/// <param name="functions">Audited DX function client.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/ssh")]
public sealed class SshController(ILogger<SshController> diagnosticLogger, IDxAiFunctionServiceClient functions) : ControllerBase
{
    /// <summary>Read configured SSH aliases without connecting.</summary>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpGet("profiles")]
    public Task<DxAiFunctionInvocationResult> ProfilesAsync(CancellationToken token)
    {
        try
        {
            return functions.CallAsync("ssh.profiles", new { }, cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshController.ProfilesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Request one Ubuntu service or Plesk status check.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("server/status")]
    public Task<DxAiFunctionInvocationResult> StatusAsync([FromBody] JsonElement parameters, CancellationToken token)
    {
        try
        {
            return functions.CallAsync("ssh.server.status", parameters, cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshController.StatusAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Select a previously staged and separately approved site build.</summary>
    /// <param name="parameters">The target revision and reviewed archive digest.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or selection result.</returns>
    [HttpPost("site/select")]
    public Task<DxAiFunctionInvocationResult> SelectSiteAsync([FromBody] JsonElement parameters, CancellationToken token)
    {
        try
        {
            return functions.CallAsync("ssh.site.select", parameters, cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshController.SelectSiteAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Request nginx validation and reload.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("nginx/reload")]
    public Task<DxAiFunctionInvocationResult> ReloadAsync([FromBody] JsonElement parameters, CancellationToken token)
    {
        try
        {
            return functions.CallAsync("ssh.nginx.reload", parameters, cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshController.ReloadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

/// <summary>Routes SFTP requests through the shared DX function policy and approval dispatcher.</summary>
/// <param name="functions">Audited DX function client.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/sftp")]
public sealed class SftpController(ILogger<SftpController> diagnosticLogger, IDxAiFunctionServiceClient functions) : ControllerBase
{
    /// <summary>Request the staging directory listing.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("list")]
    public Task<DxAiFunctionInvocationResult> ListAsync([FromBody] JsonElement parameters, CancellationToken token)
    {
        try
        {
            return functions.CallAsync("sftp.list", parameters, cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SftpController.ListAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Request an integrity-checked upload to remote staging.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("upload")]
    public Task<DxAiFunctionInvocationResult> UploadAsync([FromBody] JsonElement parameters, CancellationToken token)
    {
        try
        {
            return functions.CallAsync("sftp.upload", parameters, cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SftpController.UploadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Request an integrity-checked download to the local inbox.</summary>
    /// <param name="parameters">The exact DX function parameters for review.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The validation, review or execution result.</returns>
    [HttpPost("download")]
    public Task<DxAiFunctionInvocationResult> DownloadAsync([FromBody] JsonElement parameters, CancellationToken token)
    {
        try
        {
            return functions.CallAsync("sftp.download", parameters, cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SftpController.DownloadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
