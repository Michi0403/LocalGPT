using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Records the media inputs and results of training attempts.</summary>
public sealed partial class ModelTrainingService
{
    private sealed record MediaTrainingAttempt(Guid Id, string Folder, string Inputs, string Configuration, string Output)
    {
        public int? TrainerExitCode { get; set; }
    }

    private async Task<string> RunManagedMediaTrainingAsync(string recipe, string family, string checkpointPath,
        Func<MediaTrainingAttempt, CancellationToken, Task> stage,
        Func<MediaTrainingAttempt, Action<PythonTrainingProgress>, CancellationToken, Task<string>> train,
        CancellationToken cancellationToken)
    {
        var root = ResolveTrainingRoot();
        var userRoot = Path.GetFullPath(paths.GetLayout().UserDataRoot);
        if (!platform.IsSameOrDescendantPath(userRoot, root) || platform.PathsEqual(userRoot, root)
            || platform.IsSameOrDescendantPath(root, checkpointPath) || platform.IsSameOrDescendantPath(checkpointPath, root))
            throw new InvalidOperationException("Training requires a private job root separate from the model installation.");
        var id = Guid.NewGuid();
        var folder = Path.Combine(root, $"{family}-{id:N}", "attempts", id.ToString("N"));
        var job = new MediaTrainingAttempt(id, folder, Path.Combine(folder, "inputs"),
            Path.Combine(folder, $"{family}-config.json"), Path.Combine(folder, "output"));
        Directory.CreateDirectory(root);
        imageDeployments.EnsureRegular(userRoot, root, expectDirectory: true);
        Directory.CreateDirectory(job.Inputs);
        imageDeployments.EnsureRegular(root, job.Inputs, expectDirectory: true);
        var ownerId = Guid.NewGuid();
        using var ownerLease = new FileStream(Path.Combine(folder, $"owner-{ownerId:N}.lock"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None);
        var submittedAtUtc = DateTime.UtcNow;
        DateTime? startedAtUtc = null;
        var statePath = Path.Combine(folder, "attempt.json");

        async Task WriteStateAsync(string status)
        {
            var temporary = statePath + ".tmp";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(new
            {
                attemptId = id, ownerId, status, submittedAtUtc, startedAtUtc, updatedAtUtc = DateTime.UtcNow,
                trainerExitCode = job.TrainerExitCode, trainingKind = recipe
            }), CancellationToken.None).ConfigureAwait(false);
            File.Move(temporary, statePath, overwrite: true);
        }

        await WriteStateAsync("queued").ConfigureAwait(false);
        try
        {
            await stage(job, cancellationToken).ConfigureAwait(false);
            return await pythonJobs.RunPackagedTrainingAsync(async (report, token) =>
            {
                startedAtUtc = DateTime.UtcNow;
                await WriteStateAsync("running").ConfigureAwait(false);
                var result = await train(job, report, token).ConfigureAwait(false);
                await WriteStateAsync("completed").ConfigureAwait(false);
                return result;
            }, cancellationToken, id).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            try
            {
                await WriteStateAsync(exception is OperationCanceledException ? "cancelled" : "failed").ConfigureAwait(false);
            }
            catch (Exception stateException)
            {
                logger.LogWarning("Could not save terminal media training attempt {AttemptId} ({ErrorType}).",
                    id, stateException.GetType().Name);
            }
            throw;
        }
        finally
        {
            foreach (var path in new[] { job.Inputs, job.Configuration })
            {
                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                    else File.Delete(path);
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning("Could not clear private training inputs for attempt {AttemptId}.", id);
                }
            }
        }
    }

    private async Task<string> StageMediaInputAsync(string workspace, string relativePath, string digest, string destination,
        long maximumBytes, CancellationToken cancellationToken)
    {
        try
        {
            if (Path.IsPathRooted(relativePath) || relativePath.Contains('\\') ||
                relativePath.Split('/').Any(piece => piece is "" or "." or ".."))
                throw new InvalidOperationException("Approved media require a workspace-relative file path.");
            var source = Path.GetFullPath(Path.Combine(workspace, relativePath));
            imageDeployments.EnsureRegular(workspace, source, expectDirectory: false);
            var length = new FileInfo(source).Length;
            if (length <= 0 || length > maximumBytes)
                throw new InvalidOperationException("An approved media file falls outside the configured upload size.");
            await using (var read = File.OpenRead(source))
            await using (var write = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[65536];
                var remaining = maximumBytes;
                while (await read.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) is var count && count != 0)
                {
                    remaining -= count;
                    if (remaining < 0) throw new InvalidOperationException("An approved media file grew beyond the configured upload size.");
                    await write.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                }
            }
            if (!string.Equals(await HashTrainingFileAsync(destination, cancellationToken).ConfigureAwait(false),
                digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The bytes of an approved media file changed before training.");
            return destination;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.StageMediaInputAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
