using System.Buffers.Binary;
using System.Diagnostics;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Renders an explicitly chosen passage for playback on the same Linux computer.</summary>
/// <param name="platform">Host platform, independent of the browser.</param>
/// <param name="logger">Reports engine and playback preparation failures without the passage.</param>
public sealed class TacoSpeechService(IPlatformRuntimeService platform, ILogger<TacoSpeechService> logger)
{
    private int inUse;

    /// <summary>Finds only the system eSpeak NG binary, never a command from a prompt or a user PATH entry.</summary>
    /// <returns>Absolute executable path or null when the device must supply speech.</returns>
    private string? Engine()
    {
        try
        {
            if (platform.ProviderBootstrapToken != "linux") return null;
            if (File.Exists("/usr/bin/espeak-ng")) return "/usr/bin/espeak-ng";
            return File.Exists("/run/host/usr/bin/espeak-ng") && File.Exists("/run/host/usr/share/espeak-ng-data/phontab")
                ? "/run/host/usr/bin/espeak-ng" : null;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Local speech discovery failed ({Type}).", exception.GetType().Name);
            return null;
        }
    }

    /// <summary>Checks availability before offering on-computer rendering in the local UI.</summary>
    /// <returns>True when the reviewed system path exists.</returns>
    internal bool IsAvailable()
    {
        try { return Engine() is not null; }
        catch (Exception exception)
        {
            logger.LogWarning("Speech status unavailable ({Type}).", exception.GetType().Name);
            return false;
        }
    }

    /// <summary>Generates a bounded mono WAV through redirected standard streams. Never plays on the server.</summary>
    /// <param name="text">Plain text from the current bubble, up to 480 UTF-16 units.</param>
    /// <param name="language">Application language, mapped to a fixed voice.</param>
    /// <param name="token">Cancels when the browser stops reading or closes the bubble.</param>
    /// <returns>A complete in-memory WAV including accurate RIFF lengths.</returns>
    internal async Task<byte[]> RenderAsync(string text, string language, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var process = new Process();
        var acquired = false;
        try
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 480 || text.Contains('\0'))
                throw new ArgumentException("Choose a short spoken passage.");
            acquired = Interlocked.CompareExchange(ref inUse, 1, 0) == 0;
            if (!acquired) throw new InvalidOperationException("The local reader is busy.");
            var engine = Engine() ?? throw new InvalidOperationException("System speech is unavailable.");
            var settings = new ProcessStartInfo(engine)
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false,
                RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = "/"
            };
            settings.Environment.Clear();
            settings.Environment["LANG"] = "C.UTF-8";
            if (engine.StartsWith("/run/host/", StringComparison.Ordinal))
            {
                settings.Environment["LD_LIBRARY_PATH"] = "/run/host/usr/lib/pulseaudio:/run/host/usr/lib";
                settings.ArgumentList.Add("--path=/run/host/usr/share");
            }
            var voice = language switch { "de" => "de", "es" => "es", "fr" => "fr-fr", "uk" => "uk", "ja" => "ja", _ => "en-us" };
            foreach (var argument in new[] { "-v", voice, "-s", "160", "-b", "1", "--stdin", "--stdout" })
                settings.ArgumentList.Add(argument);
            process.StartInfo = settings;
            limit.CancelAfter(TimeSpan.FromSeconds(8));
            var ct = limit.Token;
            ct.ThrowIfCancellationRequested();
            if (!process.Start()) throw new InvalidOperationException("No local speech process.");
            var drain = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
            try
            {
                // Plain UTF-8 only. Do not interpret embedded phonemes, SSML, links or filenames.
                await process.StandardInput.WriteAsync(text.Replace("[[", "  ", StringComparison.Ordinal).AsMemory(), ct);
                process.StandardInput.Close();
                using var buffer = new MemoryStream();
                var block = new byte[16384];
                while (await process.StandardOutput.BaseStream.ReadAsync(block, ct) is var size && size > 0)
                {
                    if (buffer.Length + size > 6 * 1024 * 1024) throw new InvalidDataException("Speech exceeds the preview limit.");
                    buffer.Write(block, 0, size);
                }
                await process.WaitForExitAsync(ct);
                var wave = buffer.ToArray();
                if (process.ExitCode != 0 || wave.Length <= 44 || !wave.AsSpan(0, 4).SequenceEqual("RIFF"u8)
                    || !wave.AsSpan(8, 4).SequenceEqual("WAVE"u8) || !wave.AsSpan(36, 4).SequenceEqual("data"u8))
                    throw new InvalidDataException("System speech did not return a WAV.");
                // An unseekable eSpeak stream uses placeholder lengths. Browsers need exact sizes.
                BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), wave.Length - 8);
                BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(40), wave.Length - 44);
                return wave;
            }
            finally
            {
                if (!process.HasExited) process.Kill();
                await drain;
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            logger.LogDebug("Speech preview cancelled.");
            throw;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogWarning("Speech preview exceeded its time limit.");
            throw new TimeoutException("Local speech timed out.", exception);
        }
        catch (ArgumentException) { logger.LogWarning("Invalid speech preview input."); throw; }
        catch (Exception exception)
        {
            logger.LogWarning("System speech unavailable ({Type}).", exception.GetType().Name);
            throw;
        }
        finally { if (acquired) Interlocked.Exchange(ref inUse, 0); }
    }
}
