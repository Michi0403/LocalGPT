using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace LocalGPT.Services;

/// <summary>Windows-specific read-only GPU inventory fallback.</summary>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed partial class WindowsHardwarePlatformProbeService(ILogger<WindowsHardwarePlatformProbeService> logger) : IHardwarePlatformProbeService
{
    /// <summary>
    /// Performs probe platform gpus as part of the windows hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<IReadOnlyList<OneWireHardwareDescriptor>> ProbePlatformGpusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            try
            {
                var adapters = ReadNativeGpus(cancellationToken);
                if (adapters.Count > 0)
                    return adapters;
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or COMException)
            {
                logger.LogDebug(exception, "DXGI adapter discovery was unavailable.");
            }
        }

        try
        {
            const string script = "$i=0; Get-CimInstance Win32_VideoController | ForEach-Object { '{0}|{1}' -f $i,$_.Name; $i++ }";
            var lines = await RunProbeAsync("powershell", $"-NoProfile -NonInteractive -Command \"{script}\"", cancellationToken).ConfigureAwait(false);
            var result = new List<OneWireHardwareDescriptor>();
            foreach (var line in lines)
            {
                var parts = line.Split('|', StringSplitOptions.TrimEntries);
                if (parts.Length < 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                    continue;
                result.Add(new OneWireHardwareDescriptor
                {
                    Kind = OneWireHardwareKind.Gpu,
                    Index = index,
                    Name = parts[1],
                    Vendor = InferVendor(parts[1]),
                    DedicatedMemoryBytes = null,
                    IsOnline = true
                });
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Windows GPU fallback discovery was unavailable.");
            return [];
        }
    }

    /// <summary>Returns NVIDIA GPUs from <c>nvidia-smi</c> when the optional vendor utility is installed.</summary>
    /// <inheritdoc />
    public async Task<IReadOnlyList<OneWireHardwareDescriptor>> ProbeNvidiaGpusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var executable = ResolveOptionalExecutable("nvidia-smi", [string.Empty, ".exe", ".cmd", ".bat"]);
            if (string.IsNullOrWhiteSpace(executable))
                return [];
            var lines = await RunProbeAsync(
                executable,
                "--query-gpu=index,name,memory.total --format=csv,noheader,nounits",
                cancellationToken).ConfigureAwait(false);
            return ParseNvidiaGpus(lines);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Optional Windows NVIDIA discovery was unavailable.");
            return [];
        }
    }

    /// <summary>Returns total physical memory reported by Windows without changing device state.</summary>
    /// <inheritdoc />
    public async Task<long?> ProbeSystemMemoryBytesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (OperatingSystem.IsWindows() && ReadNativePhysicalMemory() is { } bytes)
                return bytes;

            const string script = "(Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory";
            var lines = await RunProbeAsync("powershell", $"-NoProfile -NonInteractive -Command \"{script}\"", cancellationToken).ConfigureAwait(false);
            return lines.Select(line => long.TryParse(line.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? (long?)value : null)
                .FirstOrDefault(value => value is > 0);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Windows physical-memory discovery was unavailable.");
            return null;
        }
    }

    /// <summary>Returns the processor model reported by Windows CIM without changing device state.</summary>
    /// <inheritdoc />
    public async Task<string> ProbeCpuNameAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            try
            {
                var cpu = ReadNativeCpuName();
                if (cpu.Length > 0)
                    return cpu;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                logger.LogDebug(exception, "Windows registry CPU discovery was unavailable.");
            }
        }

        try
        {
            const string script = "Get-CimInstance Win32_Processor | Select-Object -First 1 -ExpandProperty Name";
            var lines = await RunProbeAsync("powershell", $"-NoProfile -NonInteractive -Command \"{script}\"", cancellationToken).ConfigureAwait(false);
            return lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? string.Empty;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Windows CPU discovery was unavailable.");
            return string.Empty;
        }
    }

    /// <summary>Resolves an optional Windows executable from PATH before process launch.</summary>
    /// <param name="fileName">Executable base name.</param>
    /// <param name="extensions">Candidate Windows executable extensions.</param>
    /// <returns>Resolved path, or an empty string when unavailable.</returns>
    private string ResolveOptionalExecutable(string fileName, IReadOnlyList<string> extensions)
    {
        try
        {
            foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                foreach (var extension in extensions)
                {
                    var candidate = Path.Combine(directory, fileName + extension);
                    if (File.Exists(candidate))
                        return candidate;
                }
            }
            return string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            logger.LogDebug(exception, "Optional Windows hardware executable {Executable} could not be resolved from PATH.", fileName);
            return string.Empty;
        }
    }

    /// <summary>Parses bounded <c>nvidia-smi</c> CSV output into provider-neutral GPU descriptors.</summary>
    /// <param name="lines">CSV output rows.</param>
    /// <returns>Parsed NVIDIA GPU descriptors.</returns>
    private IReadOnlyList<OneWireHardwareDescriptor> ParseNvidiaGpus(IReadOnlyList<string> lines)
    {
        try
        {
            var result = new List<OneWireHardwareDescriptor>();
            foreach (var line in lines)
            {
                var parts = line.Split(',', StringSplitOptions.TrimEntries);
                if (parts.Length < 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                    continue;
                long? bytes = null;
                if (parts.Length >= 3 && long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mib) && mib > 0)
                    bytes = checked(mib * 1024L * 1024L);
                result.Add(new OneWireHardwareDescriptor
                {
                    Kind = OneWireHardwareKind.Gpu,
                    Index = index,
                    Name = parts[1],
                    Vendor = "NVIDIA",
                    DedicatedMemoryBytes = bytes,
                    IsOnline = true
                });
            }
            return result;
        }
        catch (Exception exception) when (exception is OverflowException or ArgumentException)
        {
            logger.LogDebug(exception, "Optional Windows NVIDIA output could not be parsed safely.");
            return [];
        }
    }

    /// <summary>
    /// Performs run probe as part of the windows hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="fileName">File name value supplied to the windows hardware platform probe operation and used when producing its result.</param>
    /// <param name="arguments">Arguments value supplied to the windows hardware platform probe operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<IReadOnlyList<string>> RunProbeAsync(string fileName, string arguments, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = LocalGptApplicationDataPaths.ResolveProcessWorkingDirectory()
                }
            };
            if (!process.Start()) return [];
            var outputTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if (process.ExitCode != 0) return [];
            var output = await outputTask.ConfigureAwait(false);
            return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(exception, "Windows hardware process probe timed out.");
            return [];
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(exception, "Windows hardware process probe is unavailable.");
            return [];
        }
    }

    /// <summary>
    /// Performs infer vendor as part of the windows hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="name">Name value supplied to the windows hardware platform probe operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string InferVendor(string name)
    {
        try
        {
            if (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return "NVIDIA";
            if (name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase)) return "AMD";
            if (name.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "Intel";
            if (name.Contains("Apple", StringComparison.OrdinalIgnoreCase)) return "Apple";
            return string.Empty;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError("Service method {0}.{1} failed: {2}", nameof(WindowsHardwarePlatformProbeService), nameof(InferVendor), exception);
            throw;
        }
    }
}

/// <summary>Unix implementation for Linux DRM/sysfs and macOS system_profiler GPU discovery.</summary>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class UnixHardwarePlatformProbeService(ILogger<UnixHardwarePlatformProbeService> logger) : IHardwarePlatformProbeService
{
    /// <summary>
    /// Performs probe platform gpus as part of the unix hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<IReadOnlyList<OneWireHardwareDescriptor>> ProbePlatformGpusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                return await ProbeLinuxDrmAsync(cancellationToken).ConfigureAwait(false);
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                return await ProbeMacDisplaysAsync(cancellationToken).ConfigureAwait(false);
            return [];
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Unix platform GPU discovery was unavailable; manual hardware configuration remains usable.");
            return [];
        }
    }

    /// <summary>Returns NVIDIA GPUs from <c>nvidia-smi</c> on Linux when the optional vendor utility is installed; macOS skips this irrelevant probe.</summary>
    /// <inheritdoc />
    public async Task<IReadOnlyList<OneWireHardwareDescriptor>> ProbeNvidiaGpusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                return [];
            var executable = ResolveOptionalExecutable("nvidia-smi");
            if (string.IsNullOrWhiteSpace(executable))
                return [];
            var lines = await RunProbeAsync(
                executable,
                "--query-gpu=index,name,memory.total --format=csv,noheader,nounits",
                cancellationToken).ConfigureAwait(false);
            return ParseNvidiaGpus(lines);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Optional Linux NVIDIA discovery was unavailable.");
            return [];
        }
    }

    /// <summary>Returns total physical memory from macOS <c>hw.memsize</c> or Linux <c>/proc/meminfo</c>.</summary>
    /// <inheritdoc />
    public async Task<long?> ProbeSystemMemoryBytesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                var lines = await RunProbeAsync("/usr/sbin/sysctl", "-n hw.memsize", cancellationToken).ConfigureAwait(false);
                return lines.Select(line => long.TryParse(line.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? (long?)value : null)
                    .FirstOrDefault(value => value is > 0);
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                var memInfo = await ReadTrimmedFileAsync("/proc/meminfo", cancellationToken).ConfigureAwait(false);
                var memTotal = memInfo.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .FirstOrDefault(line => line.StartsWith("MemTotal:", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrWhiteSpace(memTotal))
                    return null;
                var parts = memTotal.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length >= 2 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var kib) && kib > 0)
                    return checked(kib * 1024L);
            }

            return null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OverflowException)
        {
            logger.LogDebug(exception, "Unix physical-memory discovery was unavailable.");
            return null;
        }
    }

    /// <summary>Returns the CPU/model name from macOS sysctl or Linux procfs without changing device state.</summary>
    /// <inheritdoc />
    public async Task<string> ProbeCpuNameAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                var brand = await RunProbeAsync("/usr/sbin/sysctl", "-n machdep.cpu.brand_string", cancellationToken).ConfigureAwait(false);
                var name = brand.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(name))
                    return name;
                var model = await RunProbeAsync("/usr/sbin/sysctl", "-n hw.model", cancellationToken).ConfigureAwait(false);
                return model.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? string.Empty;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                var cpuInfo = await ReadTrimmedFileAsync("/proc/cpuinfo", cancellationToken).ConfigureAwait(false);
                foreach (var label in new[] { "model name", "Hardware", "Processor" })
                {
                    var line = cpuInfo.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .FirstOrDefault(item => item.StartsWith(label + ":", StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrWhiteSpace(line))
                        return line[(line.IndexOf(':') + 1)..].Trim();
                }
            }

            return string.Empty;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogDebug(exception, "Unix CPU discovery was unavailable.");
            return string.Empty;
        }
    }

    /// <summary>
    /// Performs probe linux drm as part of the unix hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<IReadOnlyList<OneWireHardwareDescriptor>> ProbeLinuxDrmAsync(CancellationToken cancellationToken)
    {
        try
        {
            const string drmRoot = "/sys/class/drm";
            if (!Directory.Exists(drmRoot))
                return [];

            var result = new List<OneWireHardwareDescriptor>();
            foreach (var cardPath in Directory.EnumerateDirectories(drmRoot, "card*", SearchOption.TopDirectoryOnly))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var cardName = Path.GetFileName(cardPath);
                if (cardName.Length <= 4 || !int.TryParse(cardName[4..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                    continue;

                var devicePath = Path.Combine(cardPath, "device");
                if (!Directory.Exists(devicePath))
                    continue;

                var vendorCode = await ReadTrimmedFileAsync(Path.Combine(devicePath, "vendor"), cancellationToken).ConfigureAwait(false);
                var deviceCode = await ReadTrimmedFileAsync(Path.Combine(devicePath, "device"), cancellationToken).ConfigureAwait(false);
                var vendor = vendorCode.ToLowerInvariant() switch
                {
                    "0x1002" => "AMD",
                    "0x10de" => "NVIDIA",
                    "0x8086" => "Intel",
                    _ => string.IsNullOrWhiteSpace(vendorCode) ? "DRM" : vendorCode
                };

                long? dedicatedMemoryBytes = null;
                var vramText = await ReadTrimmedFileAsync(Path.Combine(devicePath, "mem_info_vram_total"), cancellationToken).ConfigureAwait(false);
                if (long.TryParse(vramText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var vramBytes) && vramBytes > 0)
                    dedicatedMemoryBytes = vramBytes;

                var driver = string.Empty;
                try
                {
                    var driverPath = Path.Combine(devicePath, "driver");
                    if (Directory.Exists(driverPath))
                        driver = new DirectoryInfo(driverPath).LinkTarget is { Length: > 0 } linkTarget
                            ? Path.GetFileName(linkTarget.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                            : string.Empty;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    logger.LogDebug(exception, "Linux DRM driver link could not be read for card {CardIndex}.", index);
                }

                var identity = string.IsNullOrWhiteSpace(deviceCode)
                    ? $"{vendor} GPU {cardName}"
                    : $"{vendor} GPU {cardName} ({deviceCode})";
                if (!string.IsNullOrWhiteSpace(driver))
                    identity += $" · {driver}";

                result.Add(new OneWireHardwareDescriptor
                {
                    Kind = OneWireHardwareKind.Gpu,
                    Index = index,
                    Name = identity,
                    Vendor = vendor,
                    DedicatedMemoryBytes = dedicatedMemoryBytes,
                    IsOnline = true
                });
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Linux DRM hardware discovery was unavailable.");
            return [];
        }
    }

    /// <summary>
    /// Performs probe mac displays as part of the unix hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<IReadOnlyList<OneWireHardwareDescriptor>> ProbeMacDisplaysAsync(CancellationToken cancellationToken)
    {
        try
        {
            var lines = await RunProbeAsync("/usr/sbin/system_profiler", "SPDisplaysDataType", cancellationToken).ConfigureAwait(false);
            var result = new List<OneWireHardwareDescriptor>();
            string? currentName = null;
            string currentVendor = string.Empty;
            long? currentMemory = null;

            void Flush()
            {
                if (string.IsNullOrWhiteSpace(currentName))
                    return;
                result.Add(new OneWireHardwareDescriptor
                {
                    Kind = OneWireHardwareKind.Gpu,
                    Index = result.Count,
                    Name = currentName.Trim(),
                    Vendor = string.IsNullOrWhiteSpace(currentVendor) ? InferVendor(currentName) : currentVendor,
                    DedicatedMemoryBytes = currentMemory,
                    IsOnline = true
                });
                currentName = null;
                currentVendor = string.Empty;
                currentMemory = null;
            }

            foreach (var rawLine in lines)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = rawLine.Trim();
                if (line.StartsWith("Chipset Model:", StringComparison.OrdinalIgnoreCase))
                {
                    Flush();
                    currentName = line[(line.IndexOf(':') + 1)..].Trim();
                }
                else if (line.StartsWith("Vendor:", StringComparison.OrdinalIgnoreCase))
                {
                    currentVendor = line[(line.IndexOf(':') + 1)..].Trim();
                    var parenthesis = currentVendor.IndexOf('(');
                    if (parenthesis > 0)
                        currentVendor = currentVendor[..parenthesis].Trim();
                }
                else if (line.StartsWith("VRAM", StringComparison.OrdinalIgnoreCase))
                {
                    currentMemory = ParseMemoryBytes(line);
                }
            }
            Flush();
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError("Service method {0}.{1} failed: {2}", nameof(UnixHardwarePlatformProbeService), nameof(ProbeMacDisplaysAsync), exception);
            throw;
        }
    }

    /// <summary>
    /// Parses memory bytes as part of the unix hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="line">Line value supplied to the unix hardware platform probe operation and used when producing its result.</param>
    /// <returns>The long produced by the operation.</returns>
    private long? ParseMemoryBytes(string line)
    {
        try
        {
            var colon = line.IndexOf(':');
            if (colon < 0) return null;
            var value = line[(colon + 1)..].Trim();
            var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 2 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
                return null;
            var multiplier = parts[1].StartsWith("GB", StringComparison.OrdinalIgnoreCase)
                ? 1024d * 1024d * 1024d
                : parts[1].StartsWith("MB", StringComparison.OrdinalIgnoreCase)
                    ? 1024d * 1024d
                    : 1d;
            return (long)(amount * multiplier);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError("Service method {0}.{1} failed: {2}", nameof(UnixHardwarePlatformProbeService), nameof(ParseMemoryBytes), exception);
            throw;
        }
    }

    /// <summary>
    /// Reads trimmed file as part of the unix hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="path">Path value supplied to the unix hardware platform probe operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private async Task<string> ReadTrimmedFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(path))
                return string.Empty;
            return (await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(exception, "Optional Unix hardware field could not be read.");
            return string.Empty;
        }
    }

    /// <summary>Resolves an optional Unix executable from PATH before process launch.</summary>
    /// <param name="fileName">Executable base name.</param>
    /// <returns>Resolved path, or an empty string when unavailable.</returns>
    private string ResolveOptionalExecutable(string fileName)
    {
        try
        {
            foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate))
                    return candidate;
            }
            return string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            logger.LogDebug(exception, "Optional Unix hardware executable {Executable} could not be resolved from PATH.", fileName);
            return string.Empty;
        }
    }

    /// <summary>Parses bounded <c>nvidia-smi</c> CSV output into provider-neutral GPU descriptors.</summary>
    /// <param name="lines">CSV output rows.</param>
    /// <returns>Parsed NVIDIA GPU descriptors.</returns>
    private IReadOnlyList<OneWireHardwareDescriptor> ParseNvidiaGpus(IReadOnlyList<string> lines)
    {
        try
        {
            var result = new List<OneWireHardwareDescriptor>();
            foreach (var line in lines)
            {
                var parts = line.Split(',', StringSplitOptions.TrimEntries);
                if (parts.Length < 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                    continue;
                long? bytes = null;
                if (parts.Length >= 3 && long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mib) && mib > 0)
                    bytes = checked(mib * 1024L * 1024L);
                result.Add(new OneWireHardwareDescriptor
                {
                    Kind = OneWireHardwareKind.Gpu,
                    Index = index,
                    Name = parts[1],
                    Vendor = "NVIDIA",
                    DedicatedMemoryBytes = bytes,
                    IsOnline = true
                });
            }
            return result;
        }
        catch (Exception exception) when (exception is OverflowException or ArgumentException)
        {
            logger.LogDebug(exception, "Optional Linux NVIDIA output could not be parsed safely.");
            return [];
        }
    }

    /// <summary>
    /// Performs run probe as part of the unix hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="fileName">File name value supplied to the unix hardware platform probe operation and used when producing its result.</param>
    /// <param name="arguments">Arguments value supplied to the unix hardware platform probe operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<IReadOnlyList<string>> RunProbeAsync(string fileName, string arguments, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = LocalGptApplicationDataPaths.ResolveProcessWorkingDirectory()
                }
            };
            if (!process.Start()) return [];
            var outputTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if (process.ExitCode != 0) return [];
            var output = await outputTask.ConfigureAwait(false);
            return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(exception, "Unix hardware process probe timed out.");
            return [];
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(exception, "Unix hardware process probe is unavailable.");
            return [];
        }
    }

    /// <summary>
    /// Performs infer vendor as part of the unix hardware platform probe service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="name">Name value supplied to the unix hardware platform probe operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string InferVendor(string name)
    {
        try
        {
            if (name.Contains("Apple", StringComparison.OrdinalIgnoreCase)) return "Apple";
            if (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return "NVIDIA";
            if (name.Contains("AMD", StringComparison.OrdinalIgnoreCase) || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase)) return "AMD";
            if (name.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "Intel";
            return string.Empty;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError("Service method {0}.{1} failed: {2}", nameof(UnixHardwarePlatformProbeService), nameof(InferVendor), exception);
            throw;
        }
    }
}
