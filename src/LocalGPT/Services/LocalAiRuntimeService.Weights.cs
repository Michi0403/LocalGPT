using System.Security.Cryptography;
using System.Text.RegularExpressions;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Handles local model weights and their file names.</summary>
public sealed partial class LocalAiRuntimeService
{
    private bool WeightName(string? name)
    {
        try
        {
            return name is { Length: > 0 and <= 160 } && !name.Contains("..", StringComparison.Ordinal) &&
        Regex.IsMatch(name, @"\A[A-Za-z0-9][A-Za-z0-9._-]*\.(gguf|safetensors)\z", RegexOptions.CultureInvariant) &&
        !Regex.IsMatch(name, @"\A(CON|PRN|AUX|NUL|COM\d|LPT\d)\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.WeightName failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private DirectoryInfo WeightFolder()
    {
        try
        {
            var root = new DirectoryInfo(ResolveModelRoot(CurrentConfig()));
            var folder = new DirectoryInfo(Path.Combine(root.FullName, "weights"));
            if (root.LinkTarget is not null || folder.LinkTarget is not null)
                throw new InvalidDataException("A linked weight library cannot be used.");
            return folder;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.WeightFolder failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public WeightLibrary GetWeightLibrary()
    {
        try
        {
            var folder = WeightFolder();
            return new(folder.FullName, folder.Exists
                ? folder.EnumerateFiles().Where(f => WeightName(f.Name) && f.LinkTarget is null)
                    .Select(f => f.Name).Order(StringComparer.Ordinal).ToArray()
                : []);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.GetWeightLibrary failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public Task<WeightFileInfo> InspectWeightAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            return InspectWeightAsync(WeightFolder(), file, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.InspectWeightAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<WeightFileInfo> ImportWeightAsync(string file, Stream data, long bytes, bool userConfirmed, CancellationToken cancellationToken)
    {
        try
        {
            RequireConfirmation(userConfirmed, "importing a local weight file");
            await EnsureRuntimePolicyLoadedAsync(cancellationToken);
            if (!WeightName(file) || bytes < 16 || bytes > CurrentConfig().MaximumInputMegabytes * 1048576L)
                throw new InvalidDataException("Check the weight file name and the configured upload size.");
            var folder = WeightFolder();
            folder.Create();
            var stage = folder.CreateSubdirectory($".transfer-{Guid.NewGuid():N}");
            try
            {
                var staged = Path.Combine(stage.FullName, file);
                await using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[128 * 1024];
                    int count;
                    while ((count = await data.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        if (output.Length + count > bytes) throw new InvalidDataException("Unexpected file size.");
                        await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                    }
                    if (output.Length != bytes) throw new InvalidDataException("Incomplete weight file.");
                }
                var inspected = await InspectWeightAsync(stage, file, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(staged, Path.Combine(folder.FullName, file));
                return inspected;
            }
            finally { TryDeleteDirectory(stage.FullName); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.ImportWeightAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<WeightFileInfo> InspectWeightAsync(DirectoryInfo folder, string file, CancellationToken token)
    {
        try
        {
            if (!WeightName(file)) throw new InvalidDataException("Choose a GGUF or safetensors file.");
            var info = new FileInfo(Path.Combine(folder.FullName, file));
            if (folder.LinkTarget is not null || info.LinkTarget is not null || !info.Exists || info.Length < 16)
                throw new InvalidDataException("A regular weight file is required.");
            await using var input = info.OpenRead();
            byte[] header = new byte[9];
            await input.ReadExactlyAsync(header, token);
            if (file.EndsWith(".gguf", StringComparison.Ordinal)
                ? !header.AsSpan(0, 4).SequenceEqual("GGUF"u8)
                : header[8] != '{' || System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(header) > (ulong)(input.Length - 8))
                throw new InvalidDataException("Unrecognized weight file header.");
            input.Position = 0;
            return new(file, input.Length, Convert.ToHexStringLower(await SHA256.HashDataAsync(input, token)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.InspectWeightAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<WeightFileInfo> DownloadWeightAsync(WeightFileTransfer request, bool userConfirmed, CancellationToken cancellationToken)
    {
        try
        {
            RequireConfirmation(userConfirmed, "downloading a Hugging Face weight file");
            return (await TransferWeightAsync(request, false, cancellationToken)).File;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.DownloadWeightAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<string> UploadWeightAsync(WeightFileTransfer request, bool userConfirmed, CancellationToken cancellationToken)
    {
        try
        {
            RequireConfirmation(userConfirmed, "uploading a weight file to Hugging Face");
            return (await TransferWeightAsync(request, true, cancellationToken)).Commit;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.UploadWeightAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<(WeightFileInfo File, string Commit)> TransferWeightAsync(
        WeightFileTransfer request, bool upload, CancellationToken token)
    {
        try
        {
        ArgumentNullException.ThrowIfNull(request);
        if (!WeightName(request.FileName) || request.Repository is not { Length: > 0 and <= 160 } ||
            request.Repository.Contains("..", StringComparison.Ordinal) ||
            !Regex.IsMatch(request.Repository, @"\A[A-Za-z0-9][A-Za-z0-9._-]*/[A-Za-z0-9][A-Za-z0-9._-]*\z") ||
            !Regex.IsMatch(request.Sha256 ?? "", @"\A[a-fA-F0-9]{64}\z") ||
            !(upload ? request.Revision == "main" : Regex.IsMatch(request.Revision ?? "", @"\A[a-f0-9]{40}\z")))
            throw new InvalidDataException("Check the repository, exact file, revision and SHA-256.");

        await EnsureRuntimePolicyLoadedAsync(token);
        var folder = WeightFolder();
        folder.Create();
        var local = Path.Combine(folder.FullName, request.FileName);
        if (!upload && File.Exists(local)) throw new IOException("This file is already in the library.");
        var stage = folder.CreateSubdirectory($".transfer-{Guid.NewGuid():N}");
        try
        {
            var staged = Path.Combine(stage.FullName, request.FileName);
            if (upload)
            {
                if (new FileInfo(local).LinkTarget is not null) throw new InvalidDataException("Linked source.");
                // Upload a private snapshot of the exact reviewed bytes. Never open a user-entered absolute path.
                await using (var input = File.OpenRead(local))
                await using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await input.CopyToAsync(output, token);
                if (!(await InspectWeightAsync(stage, request.FileName, token)).Sha256.Equals(request.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The selected file changed. Review it again.");
            }
            var result = await RunBridgeProcessAsync("hf_weight_file", new()
            {
                ["model_id"] = request.Repository, ["revision"] = request.Revision, ["file"] = request.FileName,
                ["local_dir"] = stage.FullName, ["upload"] = upload,
                ["token_environment_variable"] = CurrentConfig().HuggingFaceTokenEnvironmentVariable
            }, TimeSpan.FromHours(12), token);
            if (!result.Succeeded)
                throw new InvalidOperationException("The transfer was not confirmed. Check access and the repository before retrying.");
            var verified = await InspectWeightAsync(stage, request.FileName, token);
            if (!verified.Sha256.Equals(request.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Weight digest mismatch.");
            if (!upload)
            {
                token.ThrowIfCancellationRequested();
                File.Move(staged, local);
            }
            return (verified, result.Metadata.GetValueOrDefault("commit") ?? "");
        }
        finally { TryDeleteDirectory(stage.FullName); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.TransferWeightAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
