using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Identifies TCP listener owners without confusing Ollama runners or desktop wrappers with servers.</summary>
internal sealed record OllamaLocalListener(string Address, int? ProcessId)
{
    /// <summary>Kernel socket identity only when the listener belongs to this non-root user.</summary>
    internal string? UserSocket { get; init; }

    public override string ToString() => $"{Address} (PID {ProcessId?.ToString() ?? "unknown"})";

}

internal sealed class OllamaListenerInspector(ILogger<OllamaListenerInspector> diagnosticLogger, IPlatformRuntimeService runtimePlatform)
{
    public async Task<IReadOnlyList<OllamaLocalListener>> FindAsync(int port, CancellationToken cancellationToken)
    {
        try
        {
            if (runtimePlatform.ProviderBootstrapToken == "windows")
            {
                var (_, output) = await RunAsync(Path.Combine(Environment.SystemDirectory, "netstat.exe"), ["-ano"], cancellationToken);
                return ParseWindows(output, port);
            }

            if (runtimePlatform.ProviderBootstrapToken == "macos")
            {
                var (_, output) = await RunAsync("/usr/sbin/lsof", ["-nP", "-a", $"-iTCP:{port}", "-sTCP:LISTEN", "-Ffptn"], cancellationToken, emptyExitIsSuccess: true);
                var listeners = ParseMac(output);
                if (listeners.Count == 0 && await HasLoopbackListenerAsync(port, cancellationToken))
                    return [new($"loopback:{port}", null)];
                return listeners;
            }

            if (runtimePlatform.ProviderBootstrapToken == "linux")
            {
                // /proc includes both address families even when a system service's PID is hidden from this user.
                var sockets = ReadLinuxSockets(port);
                if (sockets.Count == 0)
                    return [];
                var ownerByInode = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var process in Process.GetProcessesByName("ollama"))
                {
                    using (process)
                    {
                        try
                        {
                            foreach (var fd in Directory.EnumerateFiles($"/proc/{process.Id}/fd"))
                            {
                                var target = new FileInfo(fd).LinkTarget;
                                if (target is not null && target.StartsWith("socket:[", StringComparison.Ordinal) && target.EndsWith(']'))
                                    ownerByInode.TryAdd(target[8..^1], process.Id);
                            }
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                var user = File.ReadLines("/proc/self/status").FirstOrDefault(line => line.StartsWith("Uid:", StringComparison.Ordinal))?
                    .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(2);
                return sockets.Select(socket => new OllamaLocalListener(socket.Address,
                    ownerByInode.TryGetValue(socket.Inode, out var pid) ? pid : null)
                {
                    UserSocket = user == socket.Uid && user != "0" && socket.Inode != "0" ? socket.Inode : null
                }).ToArray();
            }

            throw new PlatformNotSupportedException("TCP listener ownership cannot be verified on this operating system.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OllamaListenerInspector.FindAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal IReadOnlyList<OllamaLocalListener> ParseWindows(string output, int port)
    {
        try
        {
            var suffix = $":{port}";
            return output.Split('\n')
                .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .Where(fields => fields.Length == 5 && fields[0] == "TCP" && fields[1].EndsWith(suffix, StringComparison.Ordinal)
                    && fields[2] is "0.0.0.0:0" or "[::]:0")
                .Select(fields => new OllamaLocalListener(fields[1], int.TryParse(fields[4], out var pid) && pid > 0 ? pid : null))
                .ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OllamaListenerInspector.ParseWindows failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal IReadOnlyList<OllamaLocalListener> ParseMac(string output)
    {
        try
        {
            var listeners = new List<OllamaLocalListener>();
            int? processId = null;
            string? addressFamily = null;
            foreach (var line in output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (line[0] == 'p')
                    processId = int.TryParse(line.AsSpan(1), out var pid) && pid > 0 ? pid : null;
                if (line[0] is 'p' or 'f')
                    addressFamily = null;
                if (line[0] == 't')
                    addressFamily = line[1..];
                if (line[0] == 'n')
                {
                    var address = line[1..];
                    if (address.StartsWith("*:", StringComparison.Ordinal))
                        address = (addressFamily == "IPv6" ? "[::]" : addressFamily == "IPv4" ? "0.0.0.0" : "*") + address[1..];
                    listeners.Add(new(address, processId));
                }
            }
            return listeners;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OllamaListenerInspector.ParseMac failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private List<(string Address, string Inode, string Uid)> ReadLinuxSockets(int port)
    {
        try
        {
            var sockets = new List<(string, string, string)>();
            var suffix = $":{port:X4}";
            foreach (var table in new[] { "/proc/net/tcp", "/proc/net/tcp6" })
            {
                if (table.EndsWith('6') && !File.Exists(table))
                    continue;
                foreach (var line in File.ReadLines(table).Skip(1))
                {
                    var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (fields.Length < 10 || fields[3] != "0A" || !fields[1].EndsWith(suffix, StringComparison.Ordinal))
                        continue;
                    var bytes = Convert.FromHexString(fields[1].Split(':')[0]);
                    if (BitConverter.IsLittleEndian)
                        for (var offset = 0; offset < bytes.Length; offset += 4)
                            Array.Reverse(bytes, offset, 4);
                    sockets.Add(($"{new IPEndPoint(new IPAddress(bytes), port)}", fields[9], fields[7]));
                }
            }
            return sockets;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OllamaListenerInspector.ReadLinuxSockets failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<bool> HasLoopbackListenerAsync(int port, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var address in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
            {
                using var client = new TcpClient(address.AddressFamily);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
                try
                {
                    await client.ConnectAsync(address, port, timeout.Token);
                    return true;
                }
                catch (SocketException) { }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
            }
            return false;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OllamaListenerInspector.HasLoopbackListenerAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<(int ExitCode, string Output)> RunAsync(string executable, string[] arguments,
        CancellationToken cancellationToken, bool emptyExitIsSuccess = false)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var startInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);
            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start listener inspection.");
            try
            {
                var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                var output = await stdout;
                var error = await stderr;
                if (process.ExitCode != 0 && !(emptyExitIsSuccess && process.ExitCode == 1 && error.Length == 0))
                    throw new InvalidOperationException("The operating system could not verify the local TCP listener or complete its requested action.");
                return (process.ExitCode, output);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("The operating system did not respond to local listener inspection in time.");
            }
            finally
            {
                if (!process.HasExited)
                    process.Kill();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OllamaListenerInspector.RunAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
