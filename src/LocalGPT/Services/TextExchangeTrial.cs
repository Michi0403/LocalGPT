using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>One operator-reviewed offline comparison. No adapter selection survives the process.</summary>
/// <param name="library">The local learning package repository.</param>
/// <param name="runtime">Resolves registered checkpoints and the managed interpreter.</param>
/// <param name="jobs">Admits and monitors the packaged worker.</param>
/// <param name="environment">Locates the shipped worker.</param>
/// <param name="platform">Supplies the application host platform.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
public class TextExchangeTrial(ILogger<TextExchangeTrial> diagnosticLogger, LearningExchange library, ILocalAiRuntimeService runtime,
    PythonTaskOrchestrationService jobs, IWebHostEnvironment environment, IPlatformRuntimeService platform)
{
    /// <summary>Identity, provenance and inference settings for one selected layer.</summary>
    public sealed record Adapter(string Id, string WeightsSha256, int Rank, double Scale,
        string Author, string License, string Origin);

    /// <summary>Identity of the local choice and its tokenized prompt, with no prompt contents.</summary>
    public sealed record Review(string Installation, string Package, string Checkpoint, string PromptHash,
        string TokenSignature, int TokenCount)
    {
        /// <summary>Worker selected by the format of the reviewed package.</summary>
        public string Format { get; init; } = "mlx";
        /// <summary>First reviewed adapter.</summary>
        public Adapter? First { get; init; }
        /// <summary>Optional second adapter applied together with the first.</summary>
        public Adapter? Second { get; init; }
    }

    /// <summary>Plain text from the base and from the same model with the reviewed selection.</summary>
    public sealed record Comparison(string Original, string WithAdapter)
    {
        /// <summary>First adapter in isolation, available for a pair.</summary>
        public string? FirstOnly { get; init; }
        /// <summary>Second adapter in isolation, available for a pair.</summary>
        public string? SecondOnly { get; init; }
    }

    private sealed record Receipt(string Signature, int Count, string? Original, string? WithAdapter,
        string? FirstOnly, string? SecondOnly);
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Whether this process can run the packaged Apple silicon worker.</summary>
    public bool IsSupported => platform.ToolchainPlatform == ToolchainPlatformKind.MacOS &&
        System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64;

    /// <summary>Checks host support. The worker validates the actual runtime and checkpoint during review.</summary>
    public bool Supports(string format)
    {
        try
        {
            return format == "peft" ? Environment.Is64BitProcess : format == "mlx" && IsSupported;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TextExchangeTrial.Supports failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Reviews a selection in one format, with optional compatible second weights.</summary>
    public async Task<Review> ReviewSelectionAsync(string format, string installation, string package, string? secondPackage,
        string prompt, CancellationToken token = default)
    {
        try
        {
            return (await RunAsync(format, installation, package, secondPackage, prompt, null, token)).Review;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TextExchangeTrial.ReviewSelectionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Reviews the exact prompt and selected package without generating an answer.</summary>
    public async Task<Review> ReviewAsync(string installation, string package, string prompt, CancellationToken token = default)
    {
        try
        {
            return (await RunAsync("mlx", installation, package, null, prompt, null, token)).Review;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TextExchangeTrial.ReviewAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Reviews two compatible local adapters in the order selected, without generating an answer.</summary>
    public async Task<Review> ReviewPairAsync(string installation, string package, string secondPackage, string prompt,
        CancellationToken token = default)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(secondPackage);
            return (await RunAsync("mlx", installation, package, secondPackage, prompt, null, token)).Review;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TextExchangeTrial.ReviewPairAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Runs a confirmed one-shot comparison after revalidating the selection and input.</summary>
    public async Task<Comparison> CompareAsync(Review reviewed, string prompt, bool confirmed, CancellationToken token = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(reviewed);
            if (!confirmed) throw new InvalidOperationException("Confirm this local comparison first.");
            return (await RunAsync(reviewed.Format, reviewed.Installation, reviewed.Package, reviewed.Second?.Id, prompt, reviewed, token)).Result
                ?? throw new InvalidDataException("The worker returned no comparison.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TextExchangeTrial.CompareAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Adapter Describe<T>(LearningExchange.TextLayer<T> layer) where T : LearningExchange.ITrialSettings
    {
        try
        {
            return new(layer.Id, layer.Files[1].Sha256, layer.Settings.Rank, layer.Settings.Scale,
            layer.Origin.Author, layer.Origin.License, layer.Origin.Origin);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TextExchangeTrial.Describe failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Task<(Review Review, Comparison? Result)> RunAsync(string format, string installation, string package, string? secondPackage, string prompt,
        Review? reviewed, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (!Supports(format))
                throw new PlatformNotSupportedException("This adapter format is unavailable on the current host.");
            if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > 1024)
                throw new InvalidOperationException("Enter a prompt of up to 1,024 characters.");
            var hash = Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false, true).GetBytes(prompt)));
            if (reviewed is not null && (reviewed.PromptHash != hash || reviewed.TokenSignature is not { Length: 64 }))
                throw new InvalidOperationException("Review the current prompt before comparison.");

            return jobs.RunTextTrialAsync<(Review, Comparison?)>(format, reviewed is not null, async admitted =>
            {
                // Resolve after admission so an archived package or changed registration cannot survive the queue.
                string[] ids = secondPackage is null ? [package] : [package, secondPackage];
                using var lease = library.HoldLayers(ids);
                var model = runtime.GetInstalledModels().Single(m => m.InstallationId == installation);
                return format == "peft"
                    ? await InvokeAsync(await library.ResolvePeftAsync(model, ids, admitted).ConfigureAwait(false), admitted).ConfigureAwait(false)
                    : await InvokeAsync(await library.ResolveMlxAsync(model, ids, admitted).ConfigureAwait(false), admitted).ConfigureAwait(false);
            }, token);

            async Task<(Review, Comparison?)> InvokeAsync<T>(LearningExchange.TextSource<T> source,
                CancellationToken admitted) where T : LearningExchange.ITrialSettings
            {
                var first = Describe(source.Layers[0]);
                var second = source.Layers.Length == 2 ? Describe(source.Layers[1]) : null;
                if (reviewed is not null && (reviewed.Checkpoint != source.Checkpoint ||
                    reviewed.First != first || reviewed.Second != second))
                    throw new InvalidDataException("The checkpoint or adapter selection changed after review.");
                var request = JsonSerializer.SerializeToElement(new
                {
                    format, installation, source, prompt, expected = reviewed?.TokenSignature, count = reviewed?.TokenCount
                }, json);
                var process = await jobs.InvokeTextWorkerAsync(runtime.GetManagedPythonExecutable(), environment,
                    request, admitted).ConfigureAwait(false);
                admitted.ThrowIfCancellationRequested();
                if (process.ExitCode != 0) throw new InvalidOperationException("The local adapter trial did not complete.");
                var result = JsonSerializer.Deserialize<Receipt>(process.Output, json);
                if (result is not { Signature.Length: 64, Count: > 0 and <= 512 } ||
                    !result.Signature.All(char.IsAsciiHexDigitUpper))
                    throw new InvalidDataException("Missing adapter prompt receipt.");
                var current = new Review(installation, package, source.Checkpoint, hash, result.Signature, result.Count)
                {
                    Format = format, First = first, Second = second
                };
                if (reviewed is null && result is { Original: null, WithAdapter: null, FirstOnly: null, SecondOnly: null })
                    return (current, null);
                var validSingles = second is null
                    ? result is { FirstOnly: null, SecondOnly: null }
                    : result is { FirstOnly.Length: <= 512, SecondOnly.Length: <= 512 };
                if (reviewed != current || !validSingles || result is not { Original.Length: <= 512, WithAdapter.Length: <= 512 })
                    throw new InvalidDataException("Review the changed tokenizer or adapter selection.");
                return (current, new Comparison(result.Original, result.WithAdapter)
                {
                    FirstOnly = result.FirstOnly, SecondOnly = result.SecondOnly
                });
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TextExchangeTrial.RunAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
