using System.Globalization;
using System.Text;

namespace LocalGPT;

/// <summary>Keep the installed Mac launcher's browser storage reachable across restarts.</summary>
internal sealed class BrowserOriginPreference(ILogger logger)
{
    private string Preference => LocalGptApplicationDataPaths.ResolveUserPath("runtime", "browser-port.txt");

    // macOS assigns dynamic ports in this range. Never use a URL, hostname, or other
    // configuration from launcher output. Kestrel must bind the loopback socket itself.
    private int? ParsePort(ReadOnlySpan<char> digits) =>
        digits.Length == 5 && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            && port is >= 49152 and <= 65535 ? port : null;

    private int? LastLauncherPort(string tail)
    {
        const string prefix = " LocalGPT ready at http://127.0.0.1:";
        foreach (var line in tail.Split('\n').Reverse())
        {
            if (line.Length < 19 || !line.AsSpan(19).StartsWith(prefix, StringComparison.Ordinal) ||
                !DateTime.TryParseExact(line.AsSpan(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out _)) continue;
            var suffix = line.AsSpan(19 + prefix.Length).TrimEnd();
            var marker = suffix.IndexOf(" (pid ", StringComparison.Ordinal);
            if (marker is not (5 or 6) || !suffix.EndsWith(")", StringComparison.Ordinal) ||
                suffix.Length <= marker + 7 || !int.TryParse(suffix[(marker + 6)..^1], NumberStyles.None,
                    CultureInfo.InvariantCulture, out var pid) || pid <= 0) continue;
            if (ParsePort(suffix[..marker].TrimEnd('/')) is int port) return port;
        }
        return null;
    }

    // The launcher also redirects stdout to this file. Walk back in overlapping blocks
    // so a long session or a record split at the block boundary doesn't hide the port.
    internal int? FindPreviousPort(Stream input)
    {
        const int block = 64 * 1024;
        var buffer = new byte[block + 128];
        var end = input.Length;
        var limit = Math.Max(0, end - 64L * 1024 * 1024);
        for (var offset = end; offset > limit; offset -= block)
        {
            var start = Math.Max(limit, offset - block);
            var size = (int)Math.Min(end - start, buffer.Length);
            input.Position = start;
            input.ReadExactly(buffer.AsSpan(0, size));
            if (buffer.AsSpan(0, size).IndexOf(" LocalGPT ready at http://127.0.0.1:"u8) < 0) continue;
            if (LastLauncherPort(Encoding.UTF8.GetString(buffer, 0, size)) is int port) return port;
        }
        return null;
    }

    internal int? Read()
    {
        if (LocalGptApplicationDataPaths.MacLauncherLog is not string launcherLog) return null;
        try
        {
            var file = new FileInfo(Preference);
            if (file.Exists)
                return file.LinkTarget is null && file.Length == 5 ? ParsePort(File.ReadAllText(file.FullName)) : null;
            // Older versions removed server.json on exit. Recover just the last successful
            // binding once, before the new launcher appends its own readiness message.
            var log = new FileInfo(launcherLog);
            if (!log.Exists || log.LinkTarget is not null) return null;
            using var input = log.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var previous = FindPreviousPort(input);
            if (previous.HasValue) Remember(previous.Value);
            return previous;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not read the previous browser port. Using a free loopback port.");
            return null;
        }
    }

    internal void Remember(int port)
    {
        if (LocalGptApplicationDataPaths.MacLauncherLog is null || port is < 49152 or > 65535 || File.Exists(Preference)) return;
        try
        {
            // Never replace a remembered port with a temporary fallback after a collision.
            using var output = new FileStream(Preference, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(Encoding.ASCII.GetBytes(port.ToString(CultureInfo.InvariantCulture)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not save the browser port. Browser downloads may be unavailable on the next launch.");
        }
    }
}
