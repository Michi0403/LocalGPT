using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Import reviewed files into the ordinary Council knowledge store without promoting them to training evidence.</summary>
public sealed class LearnBasePassageService(ILogger<LearnBasePassageService> diagnosticLogger, IDbContextFactory<LocalGptMemoryDbContext> database,
    IDatabaseInitializationService initialization, LocalGptCatalogService catalog, IPlatformRuntimeService platform)
{
    // The local editor can see pending and private records. Keep this query off the public function surface.
    internal async Task<(List<CouncilKnowledgeEntry> Rows, bool More)> ReviewPageAsync(string search, int page,
        CancellationToken token = default)
    {
        try
        {
            const int size = 100;
            if (page < 0 || page > int.MaxValue / size) throw new ArgumentOutOfRangeException(nameof(page));
            await initialization.InitializeAsync(token).ConfigureAwait(false);
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var passages = db.CouncilKnowledgeEntries.AsNoTracking().Where(x => x.Scope == CouncilKnowledgeEntry.PassageScope);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                passages = passages.Where(x => x.Topic.ToLower().Contains(term) || x.Source.ToLower().Contains(term) ||
                    x.SourceHash.ToLower().Contains(term) || x.Tags.ToLower().Contains(term) || x.Content.ToLower().Contains(term));
            }
            var rows = await passages.OrderBy(x => x.Source).ThenBy(x => x.SourceHash).ThenBy(x => x.Topic).ThenBy(x => x.Id)
                .Skip(page * size).Take(size + 1).ToListAsync(token).ConfigureAwait(false);
            return (rows.Take(size).ToList(), rows.Count > size);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearnBasePassageService.ReviewPageAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string ResolveDestination(string? label)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(label)) return LocalGptApplicationDataPaths.ResolveUserPath("LearningBase");
            var matches = catalog.LearnBasePresets.Where(p => p.Label == label).ToArray();
            if (matches.Length != 1 || !Path.IsPathFullyQualified(matches[0].RootPath) || !Directory.Exists(matches[0].RootPath))
                throw new InvalidOperationException("Choose a single configured LearnBase preset with an existing absolute folder.");
            var root = new DirectoryInfo(matches[0].RootPath);
            if (root.Parent == null || (root.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Choose a regular LearnBase folder.");
            return root.FullName;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearnBasePassageService.ResolveDestination failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<LearnBaseImportResult> ProcessAsync(string root, IReadOnlyList<RemoteKnowledgeImportFile> files,
        IReadOnlyList<string> tags, string destination, bool save, RemoteKnowledgeImportResult? remote,
        string? reviewedSelection, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var result = new LearnBaseImportResult
            {
                RootPath = root, ImportMode = "Complete UTF-8 passages in source order",
                DuplicatePolicy = "Resume by file, revision and position. Preserve existing edits and approvals."
            };
            var selected = files.Where(x => x.MatchesFilePolicy).OrderBy(x => x.RelativePath, StringComparer.Ordinal).ToArray();
            if (selected.Length > catalog.MaxFiles || selected.Sum(x => x.Length) > catalog.MaxTotalFileBytes)
                throw new InvalidDataException("This selection exceeds the LearnBase file or total byte limit. Narrow the file filter.");
            foreach (var file in selected)
            {
                var bytes = await ReadAsync(root, file, token).ConfigureAwait(false);
                file.Sha256 = Convert.ToHexString(SHA256.HashData(bytes));
                file.PassageCount = Split(Decode(bytes)).Count();
                file.Status = file.PassageCount == 0 ? "Empty file" : $"{file.PassageCount} passages for review";
                result.PassageCount += file.PassageCount;
                if (file.PassageCount > 0) result.PassageFileCount++;
            }
            if (remote != null)
            {
                remote.SelectionSha256 = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    // Web downloads use a retrieval timestamp as their display revision. Pin their bytes instead.
                    Version = 1, destination, remote.SourceUrl, remote.SourceKind,
                    Branch = remote.SourceKind == "GitHub" ? remote.ResolvedRevision : null, tags,
                    Files = selected.Select(x => new { x.SourceUrl, x.RelativePath, x.Sha256, x.PassageCount })
                })));
                result.RootPath = Path.Combine(destination, "ReviewedSources", remote.SelectionSha256);
                if (save && !string.Equals(remote.SelectionSha256, reviewedSelection, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The selected files, tags or destination need a fresh preview and approval.");
            }
            if (!save) return result;
            await initialization.InitializeAsync(token).ConfigureAwait(false);
            foreach (var file in selected)
            {
                token.ThrowIfCancellationRequested();
                var bytes = await ReadAsync(root, file, token).ConfigureAwait(false);
                if (Convert.ToHexString(SHA256.HashData(bytes)) != file.Sha256)
                    throw new InvalidDataException("A file changed during import. Inspect the selection again.");
                if (remote != null)
                    await SaveReviewedFileAsync(destination, result.RootPath, file, bytes, token).ConfigureAwait(false);
                if (file.PassageCount == 0) continue;
                var text = Decode(bytes);
                var relative = file.RelativePath.Replace(Path.DirectorySeparatorChar, '/');
                var document = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                    new { Origin = remote == null ? Path.GetFullPath(root) : file.SourceUrl, relative })));
                var source = remote == null ? relative : new Uri(file.SourceUrl).GetLeftPart(UriPartial.Path);
                var caption = file.Article?.Title ?? Path.GetFileName(relative);
                var tagText = string.Join("; ", new[] { "learn-base", "document:" + document }.Concat(tags));
                var rows = Split(text).Select((slice, index) => new CouncilKnowledgeEntry
                {
                    Id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"learnbase-v1/{document}/{file.Sha256}/{slice.Start.Value}")).AsSpan(0, 16)),
                    Scope = CouncilKnowledgeEntry.PassageScope, SourceHash = file.Sha256!, Source = source[..Math.Min(240, source.Length)],
                    Topic = $"{caption[..Math.Min(caption.Length, 165)]} · {index + 1:D6} / {file.PassageCount:D6}",
                    HelpfulSources = $"{source}\n{relative}\nUTF-16 [{slice.Start.Value}, {slice.End.Value})",
                    Content = text[slice], Tags = tagText[..Math.Min(400, tagText.Length)],
                    VerificationStatus = "SourceBacked", ReviewStatus = "NeedsUserReview", IsUserApproved = false
                }).ToArray();

                // Commit one complete document at a time. A retry never overwrites a curated or archived row.
                await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
                var ids = rows.Select(x => x.Id).ToArray();
                var existing = await db.CouncilKnowledgeEntries.AsNoTracking().Where(x => ids.Contains(x.Id))
                    .Select(x => new { x.Id, x.Scope, x.SourceHash, x.Content }).ToDictionaryAsync(x => x.Id, token).ConfigureAwait(false);
                foreach (var row in rows)
                {
                    if (!existing.TryGetValue(row.Id, out var saved)) db.CouncilKnowledgeEntries.Add(row);
                    else if (saved.Scope != row.Scope || saved.SourceHash != row.SourceHash || saved.Content != row.Content)
                        throw new InvalidDataException("An existing passage was edited. Resolve that revision before resuming.");
                }
                await db.SaveChangesAsync(token).ConfigureAwait(false);
                if (remote != null)
                {
                    var verified = await db.CouncilKnowledgeEntries.AsNoTracking().Where(x => ids.Contains(x.Id))
                        .Select(x => new { x.Id, x.Tags, x.SourceHash }).ToDictionaryAsync(x => x.Id, token).ConfigureAwait(false);
                    if (rows.Any(row => !verified.TryGetValue(row.Id, out var saved) || saved.SourceHash != row.SourceHash ||
                            !saved.Tags.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                .ToHashSet(StringComparer.OrdinalIgnoreCase).IsSupersetOf(tags)))
                        result.Warnings.Add($"Review topic coverage for {relative}. Stored labels differ from the requested selection.");
                }
                result.ExistingPassageCount += existing.Count;
                result.SavedKnowledgeCount += rows.Length - existing.Count;
                file.Imported = true;
                file.Status = $"{rows.Length - existing.Count} new passages, {existing.Count} already present";
            }
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearnBasePassageService.ProcessAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task SaveReviewedFileAsync(string destination, string revisionRoot, RemoteKnowledgeImportFile file,
        byte[] bytes, CancellationToken token)
    {
        try
        {
            var path = Path.GetFullPath(file.RelativePath, revisionRoot);
            var parts = Path.GetRelativePath(destination, path).Split(Path.DirectorySeparatorChar);
            if (!platform.IsSameOrDescendantPath(revisionRoot, path) || parts.Any(x => x is "." or ".." or ""))
                throw new InvalidDataException("The selected file is outside the revision folder.");
            var directory = destination;
            foreach (var part in parts.SkipLast(1))
            {
                directory = Path.Combine(directory, part);
                var info = new DirectoryInfo(directory);
                if (info.LinkTarget != null || (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                    throw new InvalidDataException("A LearnBase folder is linked. Choose a regular directory.");
                info.Create();
            }
            if (new FileInfo(path).LinkTarget != null) throw new InvalidDataException("A LearnBase file is linked.");
            if (File.Exists(path))
            {
                var original = await ReadAsync(revisionRoot, file, token).ConfigureAwait(false);
                if (!original.AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("The saved source changed. Preserve it for review.");
                return;
            }
            var temp = Path.Combine(directory, $".incoming-{Guid.NewGuid():N}");
            try
            {
                await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                    await stream.WriteAsync(bytes, token).ConfigureAwait(false);
                File.Move(temp, path, overwrite: false);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearnBasePassageService.SaveReviewedFileAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<byte[]> ReadAsync(string root, RemoteKnowledgeImportFile file, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var path = Path.GetFullPath(file.RelativePath, Path.GetFullPath(root));
            if (Path.IsPathRooted(file.RelativePath) || !platform.IsSameOrDescendantPath(root, path))
                throw new InvalidDataException("Passage outside the selected root.");
            for (FileSystemInfo? item = new FileInfo(path); item != null && platform.IsSameOrDescendantPath(root, item.FullName);
                 item = item is FileInfo f ? f.Directory : ((DirectoryInfo)item).Parent)
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("LearnBase does not follow links.");
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            var limits = catalog.GetRuntimeParameters<LearnBaseImportRuntimeParameters>("LearnBaseImportRuntimeParametersJson");
            if (stream.Length != file.Length || file.Length > Math.Min(catalog.MaxSingleFileBytes, limits.MaximumRequestedFileBytes))
                throw new InvalidDataException("A selected file changed or exceeds the LearnBase file size policy.");
            var bytes = new byte[checked((int)file.Length)];
            await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
            if (stream.ReadByte() != -1) throw new InvalidDataException("A selected file changed while being read.");
            return bytes;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearnBasePassageService.ReadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Decode(byte[] bytes)
    {
        try
        {
            try
            {
                if (bytes.Contains((byte)0)) throw new InvalidDataException("Exclude binary files from full-text import.");
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                throw new InvalidDataException("Full-text import requires UTF-8. Exclude binary files or convert the source first.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearnBasePassageService.Decode failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IEnumerable<Range> Split(string text)
    {
        try
        {
            const int length = 2048;
            for (int start = 0, end; start < text.Length; start = end)
            {
                end = Math.Min(start + length, text.Length);
                if (end < text.Length)
                {
                    int newline = text.LastIndexOf('\n', end - 1, length / 2);
                    if (newline >= 0) end = newline + 1;
                    else if (char.IsHighSurrogate(text[end - 1]) || (text[end - 1] == '\r' && text[end] == '\n')) end--;
                }
                yield return start..end;
            }
        }
        finally
        {
            diagnosticLogger.LogTrace("LearnBasePassageService.Split enumeration ended.");
        }
    }
}
