namespace LocalGPT.Services;

/// <summary>Maintains the local source and destination areas for exchange packages.</summary>
public sealed partial class LearningExchange
{
    private string SourceArea(Operation action)
    {
        try
        {
            return action switch
    {
        Operation.Import => "incoming",
        Operation.Export or Operation.Archive or Operation.Deduplicate or Operation.PinText => "library",
        Operation.Restore => "archive",
        _ => throw new InvalidDataException("Unsupported learning package operation.")
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.SourceArea failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // The lock stays outside the movable directory. It contains no package data and survives a restart.
    private FileStream OpenPackageLock(string id, bool exclusive)
    {
        try
        {
            if (!IsId(id)) throw new InvalidDataException("Invalid package identity.");
            var path = Path.Combine(Area("locks", create: true), id);
            if (new FileInfo(path).LinkTarget is not null) throw new InvalidDataException("Linked package lock.");
            if (File.Exists(path)) Check(path, false);
            return File.Open(path, FileMode.OpenOrCreate, exclusive ? FileAccess.ReadWrite : FileAccess.Read,
                exclusive ? FileShare.None : FileShare.Read);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.OpenPackageLock failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // The Python worker opens the weights by path after .NET validates the complete stack.
    internal IDisposable HoldLayers(IReadOnlyList<string> ids)
    {
        if (ids.Count is < 1 or > 4 || ids.Distinct().Count() != ids.Count)
            throw new InvalidDataException("Select one to four distinct adapters.");
        var lease = new LayerLease();
        try
        {
            foreach (var id in ids) lease.Files.Add(OpenPackageLock(id, exclusive: false));
            return lease;
        }
        catch
        {
            diagnosticLogger.LogError("LearningExchange.HoldLayers failed.");

            lease.Dispose();
            throw;
        }
    }

    private sealed class LayerLease : IDisposable
    {
        internal List<FileStream> Files { get; } = [];

        public void Dispose()
        {
            foreach (var file in Files) file.Dispose();
            Files.Clear();
        }
    }
}
