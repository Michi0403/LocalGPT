using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LocalGPT.PluginContracts;

// LocalGPT loads this entry point after review. Keep filesystem privileges out of the example.
/// <summary>Reviews proposed text replacements in memory without granting the plugin filesystem access.</summary>
public sealed class LocalGptUserRuntimePlugin : ILocalGptRuntimePlugin
{
    // Standalone plug-ins reference only the BCL and the public plug-in contracts.
    private readonly FileReviewService review = new(new TraceSource(nameof(FileReviewService)));

    public Task<string> ExecuteAsync(JsonElement parameters, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (parameters.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Expected an object with source, find and replacement.");

        string? source = null, find = null, replacement = null;
        foreach (var field in parameters.EnumerateObject())
        {
            if (field.Value.ValueKind != JsonValueKind.String)
                throw new ArgumentException("All three values must be strings.");
            switch (field.Name)
            {
                case "source" when source is null: source = field.Value.GetString(); break;
                case "find" when find is null: find = field.Value.GetString(); break;
                case "replacement" when replacement is null: replacement = field.Value.GetString(); break;
                default: throw new ArgumentException("Unknown or duplicate property.");
            }
        }

        if (string.IsNullOrEmpty(source) || source.Length > 32768 || string.IsNullOrEmpty(find) ||
            find.Length > 2048 || replacement is null || replacement.Length > 2048)
            throw new ArgumentException("Supply source (1–32768), find (1–2048) and replacement (0–2048) in UTF-16 units.");
        var result = review.Preview(source, find, replacement);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(result);
    }
}

internal sealed class FileReviewService(TraceSource diagnosticLogger)
{
    public string Preview(string source, string find, string replacement)
    {
        try
        {
            var offset = source.IndexOf(find, StringComparison.Ordinal);
            // Start one code unit later so overlapping matches also require clarification.
            if (offset < 0 || source.IndexOf(find, offset + 1, StringComparison.Ordinal) >= 0 || find == replacement)
                return JsonSerializer.Serialize(new
                {
                    status = offset < 0 ? "missing" : find == replacement ? "unchanged" : "ambiguous",
                    applied = false
                });

            var candidate = source.Remove(offset, find.Length).Insert(offset, replacement);
            return JsonSerializer.Serialize(new
            {
                status = "review", applied = false, offsetUtf16 = offset,
                before = find, after = replacement,
                sourceTextSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source))),
                proposedTextSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(candidate)))
            });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.TraceEvent(TraceEventType.Error, 1, "FileReviewService.Preview failed ({0}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
