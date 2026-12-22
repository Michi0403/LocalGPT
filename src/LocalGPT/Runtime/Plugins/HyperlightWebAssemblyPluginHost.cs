using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Hyperlight;
using LocalGPT.Services;

namespace LocalGPT.Runtime.Plugins;

/// <summary>Compiles and runs WASI Preview 1 plugins through the provisioned Hyperlight Node guest.</summary>
/// <param name="sandbox">Backend-owned MicroVM executor.</param>
/// <param name="definitionSupport">Validates supplied module bytes.</param>
/// <param name="hyperlight">Resolves the verified compiler in the installed Hyperlight bundle.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
public sealed class HyperlightWebAssemblyPluginHost(ILogger<HyperlightWebAssemblyPluginHost> diagnosticLogger, SessionSandboxExecutionService sandbox, RuntimePluginDefinitionSupport definitionSupport,
    HyperlightRuntimeBundle hyperlight)
{
    internal const int MaximumModuleBytes = 40 * 1024;
    internal const int MaximumTextBytes = 64 * 1024;
    private const int MaximumArgumentBytes = 16 * 1024;

    internal const string StarterSource = """
        (module
          (import "wasi_snapshot_preview1" "fd_write" (func $write (param i32 i32 i32 i32) (result i32)))
          (memory (export "memory") 1)
          (data (i32.const 16) "Hello from Hyperlight\0a")
          (func (export "_start")
            (i32.store (i32.const 0) (i32.const 16))
            (i32.store (i32.const 4) (i32.const 22))
            (drop (call $write (i32.const 1) (i32.const 0) (i32.const 1) (i32.const 8)))))
        """;

    private const string WasiSetup = """
        const { WASI } = require('node:wasi');
        const wasi = new WASI({version: 'preview1', args: guestArgs, env: {}, preopens: {}, returnOnExit: true});
        function validate(bytes) {
            const mod = new WebAssembly.Module(bytes);
            if (!WebAssembly.Module.imports(mod).every(item =>
                item.module === 'wasi_snapshot_preview1' && item.kind === 'function' &&
                Object.hasOwn(wasi.wasiImport, item.name) && typeof wasi.wasiImport[item.name] === 'function') ||
                !WebAssembly.Module.exports(mod).some(item => item.name === '_start' && item.kind === 'function') ||
                !WebAssembly.Module.exports(mod).some(item => item.name === 'memory' && item.kind === 'memory')) {
                throw new Error('Unsupported WASI command interface');
            }
            return mod;
        }
        """;

    internal async Task<(RuntimePluginBuildResult Result, string? Payload)> BuildAsync(
        RuntimePluginDefinition definition, CancellationToken cancellationToken)
    {
        try
        {
        var compiler = string.Empty;
        var build = string.Empty;
        if (!string.IsNullOrWhiteSpace(definition.SourceCode))
        {
            compiler = await ReadVerifiedCompilerAsync(cancellationToken).ConfigureAwait(false);
            build = $$"""
                const wabt = await WabtModule();
                const wat = wabt.parseWat('plugin.wat', Buffer.from('{{Encode(definition.SourceCode)}}', 'base64').toString('utf8'));
                try {
                    wat.resolveNames();
                    wat.validate();
                    bytes = Buffer.from(wat.toBinary({}).buffer);
                } finally {
                    wat.destroy();
                }
                """;
        }

        var source = $$"""
            {{compiler}}
            const guestArgs = [];
            {{WasiSetup}}
            (async () => {
                let bytes = Buffer.from('{{definition.PackagePayloadBase64}}', 'base64');
                {{build}}
                if (bytes.length > {{MaximumModuleBytes}}) throw new Error('Module too large');
                validate(bytes);
                process.stdout.write(bytes.toString('base64') + '\n');
            })().catch(() => {
                console.error('Invalid WAT or unsupported WASI Preview 1 command.');
                process.exitCode = 1;
            });
            """;
        var run = await sandbox.RunWebAssemblyAsync(definition.Id, source, compiling: true, cancellationToken).ConfigureAwait(false);
        var result = new RuntimePluginBuildResult
        {
            PluginId = definition.Id,
            Status = "BuildFailed",
            Message = $"Hyperlight build {run.RunId:D}: {run.Status}. {run.Diagnostic}"
        };
        if (run.Status != "Completed" || run.ExitCode != 0 || run.OutputTruncated)
            return (result, null);

        // Only the pinned compiler wrapper runs here. Require exactly one complete canonical binary record.
        var payload = run.StandardOutput.TrimEnd('\r', '\n');
        if (!definitionSupport.TryReadWebAssemblyModule(payload, out var module))
        {
            result.Message = $"Hyperlight build {run.RunId:D} returned an invalid WebAssembly artifact.";
            return (result, null);
        }

        result.Succeeded = true;
        result.Status = "Loaded";
        result.Message = $"Verified WASI Preview 1 module in Hyperlight run {run.RunId:D}. SHA-256 {Convert.ToHexString(SHA256.HashData(module))}.";
        return (result, payload);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("HyperlightWebAssemblyPluginHost.BuildAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<SessionSandboxRunSnapshot> InvokeAsync(RuntimePluginDefinition definition,
        JsonElement parameters, DxAiFunctionInvocationRequest request, CancellationToken cancellationToken)
    {
        try
        {
        if (!definitionSupport.TryReadWebAssemblyModule(definition.PackagePayloadBase64, out var module))
            throw new InvalidOperationException("The saved WebAssembly module is missing or invalid.");
        var arguments = parameters.GetRawText();
        if (Encoding.UTF8.GetByteCount(arguments) > MaximumArgumentBytes)
            throw new ArgumentException("WebAssembly parameters exceed 16 KiB.");
        var source = $$"""
            const { createHash } = require('node:crypto');
            const guestArgs = ['plugin.wasm', Buffer.from('{{Encode(arguments)}}', 'base64').toString('utf8')];
            {{WasiSetup}}
            const bytes = Buffer.from('{{definition.PackagePayloadBase64}}', 'base64');
            if (createHash('sha256').update(bytes).digest('hex') !== '{{Convert.ToHexStringLower(SHA256.HashData(module))}}')
                throw new Error('Module digest mismatch');
            const instance = new WebAssembly.Instance(validate(bytes), {wasi_snapshot_preview1: wasi.wasiImport});
            process.exitCode = wasi.start(instance);
            """;
        return sandbox.RunWebAssemblyAsync(request.ConversationId ?? request.OperationId ?? definition.Id, source,
            compiling: false, cancellationToken, request.ConversationId, request.ProjectId);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("HyperlightWebAssemblyPluginHost.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string> ReadVerifiedCompilerAsync(CancellationToken cancellationToken)
    {
        try
        {
            var path = hyperlight.ResolveCompiler();
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), HyperlightRuntimeBundle.CompilerSha256, StringComparison.Ordinal))
                throw new InvalidOperationException("The Hyperlight WAT compiler failed SHA-256 verification.");
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("HyperlightWebAssemblyPluginHost.ReadVerifiedCompilerAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Encode(string value)
    {
        try
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("HyperlightWebAssemblyPluginHost.Encode failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
