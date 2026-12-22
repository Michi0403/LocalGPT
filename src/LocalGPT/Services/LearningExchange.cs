using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Maintains immutable, model-bound learning packages outside the training and serving stores.</summary>
public sealed partial class LearningExchange(ILogger<LearningExchange> diagnosticLogger, ILocalGptApplicationPathService paths)
{
    internal sealed record Part(string Name, long Bytes, string Sha256);
    internal sealed record Source(string Format, string Author, string License, string Origin, string? Parent = null);
    internal sealed record Manifest(int Schema, string Model, string Revision, string Checkpoint, Source Source, Part[] Files);
    internal enum Operation { Import, Export, Archive, Restore, Deduplicate, PinText }
    internal sealed record Preview(string Folder, string Id, Manifest Package, Operation Action, bool Raw,
        ExampleSummary? Examples, string? ChildId, AdapterExport? PortableAdapter = null, string? TextCheckpoint = null);
    internal sealed record LibraryItem(string Id, string Format, string Author, string? Parent, bool RequiresTextReview);
    internal sealed record LibraryView(IReadOnlyList<LibraryItem> Items, int Unreadable);
    internal sealed record Layer(string Id, string Path, string Hash);
    internal sealed record Stack(string Digest, string Checkpoint, Layer[] Layers, Part[] BaseFiles)
    {
        internal object Parameters() => new
        {
            stack_sha256 = Digest, checkpoint_sha256 = Checkpoint,
            checkpoint_files = BaseFiles.Select(f => new { file = f.Name, sha256 = f.Sha256 }),
            layers = Layers.Select(l => new { package = l.Id, adapter_path = l.Path, adapter_sha256 = l.Hash })
        };
    }

    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, PropertyNameCaseInsensitive = false, MaxDepth = 12,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    private string Root => Path.Combine(paths.GetLayout().UserDataRoot, "LearningExchange");
    private string Digest<T>(T value)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, json)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.Digest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private bool IsId(string? value)
    {
        try
        {
            return value is { Length: 64 } && value.All(char.IsAsciiHexDigitUpper);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.IsId failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void Check(string path, bool directory)
    {
        try
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device))
                != (directory ? FileAttributes.Directory : 0))
                throw new InvalidDataException("A learning package must use regular files and directories without links.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.Check failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Area(string area, bool create = false)
    {
        try
        {
            var path = Path.Combine(Root, area);
            foreach (var directory in new[] { paths.GetLayout().UserDataRoot, Root, path })
            {
                if (create && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
                Check(directory, true);
            }
            return path;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.Area failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Prepare()
    {
        try
        {
            foreach (var area in new[] { "incoming", "library", "outgoing", "archive", "locks", "reviews" }) Area(area, create: true);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.Prepare failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Folder(string area, string name)
    {
        try
        {
            if (name is not { Length: >= 1 and <= 80 } || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
                (area != "incoming" && !IsId(name)))
                throw new InvalidDataException("Choose a single portable learning folder name.");
            var path = Path.Combine(Area(area), name);
            Check(path, true);
            return path;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.Folder failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal IReadOnlyList<string> Incoming()
    {
        try
        {
            var root = Area("incoming");
            return Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>()
                .Where(s => s.Length <= 80 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                .Order(StringComparer.Ordinal).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.Incoming failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string[] Members(string format)
    {
        try
        {
            return Learning.TrainingPack.Members(format);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.Members failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void ValidateSource(Source source)
    {
        try
        {
            if (source is null || new[] { source.Author, source.License, source.Origin }.Any(s =>
                string.IsNullOrWhiteSpace(s) || s.Length > 160 || s.Any(c => c < 32 || c > 126)) ||
                source.Parent is not null && !IsId(source.Parent))
                throw new InvalidDataException("Supply portable author, license, origin and optional parent identity.");
            _ = Members(source.Format);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.ValidateSource failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsText(string format)
    {
        try
        {
            return format is "examples" or "mlx" or "peft";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.IsText failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private bool RequiresTextReview(Manifest item)
    {
        try
        {
            return item.Schema == 1 && IsText(item.Source.Format);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.RequiresTextReview failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record CheckpointInventory(string Original, string WithTemplates, Part[] OriginalFiles, Part[] TextFiles)
    {
        internal string ForSchema(int schema) => schema switch
        {
            1 => Original,
            2 => WithTemplates,
            _ => throw new InvalidDataException("Unknown learning package schema.")
        };
    }

    private async Task<CheckpointInventory> CheckpointAsync(LocalAiModelInstallation model, CancellationToken token)
    {
        try
        {
            if (model.TrustRemoteCode || string.IsNullOrWhiteSpace(model.ModelId) ||
                model.Revision is not { Length: 40 } || !model.Revision.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("Select an installed model pinned to an exact commit with remote code disabled.");

            var root = model.LocalPath;
            var entries = new List<Part>();
            var inspected = 0;
            await Visit(root, 0);
            if (!entries.Any(e => e.Name.EndsWith(".safetensors", StringComparison.Ordinal)))
                throw new InvalidDataException("A complete local safetensors checkpoint is required.");
            // Keep v1 identities and image runtime inventories stable, including when a template is added later.
            var all = entries.OrderBy(e => e.Name, StringComparer.Ordinal).ToArray();
            var original = all.Where(e => OriginalFile(e.Name)).ToArray();
            var legacy = Digest(original);
            return new(legacy, all.Length == original.Length ? legacy : Digest(all), original, all);

            bool OriginalFile(string file) => Path.GetExtension(file) is ".json" or ".safetensors" or ".txt" or ".model" or ".vocab" or ".tiktoken";

            // Tokenizers can open these files on case-insensitive volumes even when the casing differs.
            bool TextFile(string file) => OriginalFile(file.ToLowerInvariant()) ||
                Path.GetExtension(file).ToLowerInvariant() is ".jinja" or ".jinja2" or ".bpe" or ".spm";

            async Task Visit(string directory, int depth)
            {
                Check(directory, true);
                foreach (var file in Directory.EnumerateFileSystemEntries(directory))
                {
                    token.ThrowIfCancellationRequested();
                    if (++inspected > 4096 || depth > 8) throw new InvalidDataException("Checkpoint layout exceeds limits.");
                    if (Directory.Exists(file))
                    {
                        if (Path.GetFileName(file) is not (".cache" or ".git")) await Visit(file, depth + 1);
                        continue;
                    }
                    if (!TextFile(file)) continue;
                    Check(file, false);
                    var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    await using var stream = File.OpenRead(file);
                    entries.Add(new(relative, stream.Length, Convert.ToHexString(await SHA256.HashDataAsync(stream, token))));
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.CheckpointAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<Manifest> ReadManifestAsync(string root, CancellationToken token)
    {
        try
        {
            var path = Path.Combine(root, "manifest.json");
            Check(path, false);
            var bytes = await ReadLimitedAsync(path, 16384, token);
            var manifest = JsonSerializer.Deserialize<Manifest>(bytes, json) ?? throw new InvalidDataException("Missing manifest.");
            if (manifest.Schema is not (1 or 2) || !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(manifest, json)))
                throw new InvalidDataException("Invalid package schema or canonical form.");
            ValidateSource(manifest.Source);
            if (manifest.Schema == 2 && !IsText(manifest.Source.Format))
                throw new InvalidDataException("Schema 2 is reserved for text packages.");
            return manifest;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.ReadManifestAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Browsing checks small manifests only. Review, copy and rendering still verify all payload bytes.
    internal async Task<LibraryView> BrowseAsync(LocalAiModelInstallation model, bool archived, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var items = new List<LibraryItem>();
            int unreadable = 0;
            CheckpointInventory? checkpoint = null;
            var area = archived ? "archive" : "library";
            foreach (var id in Directory.EnumerateDirectories(Area(area)).Select(Path.GetFileName).OfType<string>().Where(IsId))
            {
                token.ThrowIfCancellationRequested();
                Manifest entry;
                try
                {
                    entry = await ReadManifestAsync(Folder(area, id), token);
                    if (Digest(entry) != id || !IsId(entry.Checkpoint) || entry.Files is null ||
                        entry.Files.Any(f => f is null || f.Bytes <= 0 || !IsId(f.Sha256)) ||
                        !entry.Files.Select(f => f.Name).SequenceEqual(Members(entry.Source.Format)))
                        throw new InvalidDataException("Library manifest identity changed.");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
                {
                    unreadable++;
                    continue;
                }

                if (entry.Model != model.ModelId || entry.Revision != model.Revision) continue;
                checkpoint ??= await CheckpointAsync(model, token);
                if (entry.Checkpoint == checkpoint.ForSchema(entry.Schema))
                    items.Add(new(id, entry.Source.Format, entry.Source.Author, entry.Source.Parent, RequiresTextReview(entry)));
            }
            return new(items.OrderBy(item => item.Format, StringComparer.Ordinal)
                .ThenBy(item => item.Author, StringComparer.Ordinal).ThenBy(item => item.Id, StringComparer.Ordinal).ToList(), unreadable);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.BrowseAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<Preview> PreviewAsync(LocalAiModelInstallation model, string name, Operation action, Source? raw,
        CancellationToken token)
    {
        try
        {
            if (action != Operation.Import && raw is not null) throw new InvalidDataException("A stored manifest is required.");
            var root = Folder(SourceArea(action), name);
            var checkpoint = await CheckpointAsync(model, token);
            var entry = await InspectAsync(root, name, model, checkpoint, action != Operation.Import, raw, token);
            if (action == Operation.PinText)
            {
                if (!RequiresTextReview(entry.Package))
                    throw new InvalidOperationException("Choose a legacy text package for review.");
                var child = PinText(entry.Package, entry.Id, checkpoint.WithTemplates);
                return new(name, entry.Id, entry.Package, action, false, entry.Examples, Digest(child),
                    TextCheckpoint: checkpoint.WithTemplates);
            }
            if (RequiresTextReview(entry.Package) && action is Operation.Export or Operation.Deduplicate)
                throw new InvalidOperationException("Review the current tokenizer and chat templates before using this legacy package.");
            var childId = action == Operation.Deduplicate ? Digest(DistinctVersion(entry.Package, entry.Id, entry.Examples)) : null;
            AdapterExport? portable = null;
            if (action == Operation.Export && entry.Package.Source.Format is "mlx" or "peft")
            {
                portable = await PrepareAdapterExportAsync(root, entry.Package, token);
                if (portable.File != entry.Package.Files[0])
                    childId = Digest(AdapterVersion(entry.Package, entry.Id, portable));
            }
            return new(name, entry.Id, entry.Package, action, raw is not null, entry.Examples, childId, portable);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.PreviewAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Manifest PinText(Manifest item, string parent, string checkpoint)
    {
        try
        {
            return item with
    {
        Schema = 2, Checkpoint = checkpoint, Source = item.Source with { Parent = parent }
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.PinText failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<(string Id, Manifest Package, ExampleSummary? Examples)> InspectAsync(string root, string name, LocalAiModelInstallation model, CheckpointInventory inventory,
        bool stored, Source? raw, CancellationToken token, List<ModelTrainingExample>? training = null)
    {
        try
        {
            var original = stored || raw is null ? await ReadManifestAsync(root, token) : null;
            var source = original?.Source ?? raw ?? throw new InvalidDataException("Missing source.");
            if (original is null) ValidateSource(source);
            var schema = original?.Schema ?? (IsText(source.Format) ? 2 : 1);
            var checkpoint = inventory.ForSchema(schema);
            if (original is not null && (original.Model != model.ModelId || original.Revision != model.Revision ||
                original.Checkpoint != checkpoint))
                throw new InvalidDataException("Package model or base checkpoint differs.");
            if (source.Format is "sd-unet" or "instruct-pix2pix" or "cogvideo")
            {
                var indexPath = Path.Combine(model.LocalPath, "model_index.json");
                Check(indexPath, false);
                var index = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(await ReadLimitedAsync(indexPath, 65536, token), json);
                if (index is null || !index.TryGetValue("_class_name", out var pipeline) ||
                    (source.Format, pipeline.GetString()) is not (("sd-unet", "StableDiffusionPipeline") or
                        ("instruct-pix2pix", "StableDiffusionInstructPix2PixPipeline") or
                        ("cogvideo", "CogVideoXPipeline" or "CogVideoXImageToVideoPipeline")))
                    throw new InvalidDataException("This adapter needs a different model architecture.");
            }
            var members = Members(source.Format);
            var allowed = original is null ? members : members.Append("manifest.json").ToArray();
            if (!Directory.EnumerateFileSystemEntries(root).Take(allowed.Length + 1).Select(Path.GetFileName)
                    .Order(StringComparer.Ordinal).SequenceEqual(allowed.Order(StringComparer.Ordinal)))
                throw new InvalidDataException("Unexpected file or incomplete learning package.");

            var files = new List<Part>();
            ExampleSummary? examples = null;
            foreach (var member in members)
            {
                var path = Path.Combine(root, member);
                Check(path, false);
                if (source.Format == "examples")
                {
                    var inspected = await InspectExamplesAsync(path, null, token, training);
                    examples = inspected.Summary;
                    files.Add(inspected.File);
                }
                else files.Add(await InspectFileAsync(path, source.Format, token));
            }
            var package = new Manifest(schema, model.ModelId, model.Revision, checkpoint, source, files.ToArray());
            var id = Digest(package);
            if (original is not null && Digest(original) != id || stored && id != name)
                throw new InvalidDataException("Learning package identity changed.");
            return (id, package, examples);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.InspectAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task CommitAsync(LocalAiModelInstallation model, Preview reviewed, bool confirmed, bool consentExamples,
        CancellationToken token)
    {
        try
        {
            if (!confirmed || reviewed.Package.Source.Format == "examples" && !consentExamples)
                throw new InvalidOperationException("Confirm this specific operation and review examples separately.");
            token.ThrowIfCancellationRequested();
            using var lease = OpenPackageLock(reviewed.Id, exclusive: true);
            var fresh = await PreviewAsync(model, reviewed.Folder, reviewed.Action, reviewed.Raw ? reviewed.Package.Source : null, token);
            if (fresh.Id != reviewed.Id || fresh.Id != Digest(reviewed.Package) || fresh.Examples != reviewed.Examples ||
                fresh.ChildId != reviewed.ChildId || fresh.PortableAdapter?.File != reviewed.PortableAdapter?.File ||
                fresh.TextCheckpoint != reviewed.TextCheckpoint)
                throw new InvalidDataException("The selected package changed after preview.");
            var source = Folder(SourceArea(fresh.Action), fresh.Folder);
            if (fresh.Action is Operation.Archive or Operation.Restore)
            {
                var destination = Area(fresh.Action == Operation.Archive ? "archive" : "library");
                token.ThrowIfCancellationRequested();
                Directory.Move(source, Path.Combine(destination, fresh.Id));
                return;
            }

            using var childLease = fresh.ChildId is { } child ? OpenPackageLock(child, exclusive: true) : null;
            var targetId = fresh.ChildId ?? fresh.Id;
            var package = fresh.Action switch
            {
                Operation.PinText => PinText(fresh.Package, fresh.Id, fresh.TextCheckpoint!),
                Operation.Deduplicate => DistinctVersion(fresh.Package, fresh.Id, fresh.Examples),
                Operation.Export when fresh.PortableAdapter is { } portable => AdapterVersion(fresh.Package, fresh.Id, portable),
                _ => fresh.Package
            };
            if (fresh.Action != Operation.Export && Path.Exists(Path.Combine(Area("archive"), targetId)))
                throw new InvalidOperationException("Restore the archived package instead of creating a second copy.");
            var target = Area(fresh.Action == Operation.Export ? "outgoing" : "library");
            var stage = Path.Combine(Area("library"), $".pending-{Guid.NewGuid():N}");
            Directory.CreateDirectory(stage);
            try
            {
                foreach (var part in fresh.Package.Files)
                {
                    var path = Path.Combine(source, part.Name);
                    Check(path, false);
                    await using var output = new FileStream(Path.Combine(stage, part.Name), FileMode.CreateNew, FileAccess.Write);
                    if (fresh.PortableAdapter is { } rewritten && part.Name == rewritten.File.Name)
                    {
                        await output.WriteAsync(rewritten.Content, token);
                        continue;
                    }
                    if (fresh.Action == Operation.Deduplicate)
                    {
                        var written = await InspectExamplesAsync(path, output, token);
                        if (written.File != part || written.Summary != fresh.Examples)
                            throw new InvalidDataException("The selected examples changed during preparation.");
                        continue;
                    }
                    await using var input = File.OpenRead(path);
                    var buffer = new byte[131072];
                    for (long remaining = part.Bytes; remaining > 0;)
                    {
                        int count = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(remaining, buffer.Length)), token);
                        if (count == 0) throw new EndOfStreamException();
                        await output.WriteAsync(buffer.AsMemory(0, count), token);
                        remaining -= count;
                    }
                    if (input.ReadByte() != -1) throw new InvalidDataException("File size changed after preview.");
                }
                await using (var manifest = new FileStream(Path.Combine(stage, "manifest.json"), FileMode.CreateNew, FileAccess.Write))
                    await JsonSerializer.SerializeAsync(manifest, package, json, token);
                var current = await CheckpointAsync(model, token);
                await InspectAsync(stage, targetId, model, current, true, null, token);
                if (fresh.PortableAdapter is not null && (await PrepareAdapterExportAsync(stage, package, token)).File != fresh.PortableAdapter.File)
                    throw new InvalidDataException("The portable adapter configuration changed during preparation.");
                token.ThrowIfCancellationRequested();
                Directory.Move(stage, Path.Combine(target, targetId));
            }
            finally
            {
                if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.CommitAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<Stack> ResolveAsync(LocalAiModelInstallation model, IReadOnlyList<string> ids, CancellationToken token)
    {
        try
        {
            if (ids.Count is < 1 or > 4 || ids.Distinct().Count() != ids.Count ||
                !model.Capabilities.Contains(LocalAiCapability.ImageGeneration))
                throw new InvalidDataException("Select one to four distinct Stable Diffusion adapters.");
            var checkpoint = await CheckpointAsync(model, token);
            var layers = new List<Layer>();
            foreach (var id in ids)
            {
                var folder = Folder("library", id);
                var entry = await InspectAsync(folder, id, model, checkpoint, true, null, token);
                var part = entry.Package.Files[0];
                if (entry.Package.Source.Format != "sd-unet" || layers.Any(l => l.Hash == part.Sha256))
                    throw new InvalidDataException("Only distinct Stable Diffusion UNet weights can be combined here.");
                layers.Add(new(id, Path.Combine(folder, part.Name), part.Sha256));
            }
            return new(Digest(ids), checkpoint.Original, layers.ToArray(), checkpoint.OriginalFiles);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.ResolveAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
