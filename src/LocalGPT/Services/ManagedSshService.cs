using System.Security.Cryptography;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Applies profile restrictions to SSH and SFTP operations.</summary>
internal sealed class ManagedSshService(IConfiguration configuration, ILocalGptApplicationPathService paths,
    ISshTransport transport, SshFilePolicy names, ILogger<ManagedSshService> logger) : IManagedSshService
{
    public IReadOnlyList<SshTarget> Targets()
    {
        try
        {
            return Profiles()
        .Select(p => new SshTarget(p.Alias, p.Revision, p.AllowUpload, p.AllowDownload, p.AllowReload, p.AllowSiteSelection, p.MaxBytes))
        .OrderBy(x => x.Profile, StringComparer.Ordinal).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ManagedSshService.Targets failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IEnumerable<SshProfile> Profiles()
    {
        try
        {
            foreach (var section in configuration.GetSection("Ssh:Profiles").GetChildren())
            {
                if (!names.PortableName(section.Key) || section.Key.Length > 48 || section["Host"] is not { } host ||
                    Uri.CheckHostName(host) == UriHostNameType.Unknown || section["UserName"] is not { } user ||
                    !names.PortableName(user) || user.Equals("root", StringComparison.OrdinalIgnoreCase) ||
                    section["PrivateKeyPath"] is not { } keyPath || !Path.IsPathFullyQualified(keyPath) ||
                    section["RemoteRoot"] is not { } root || !root.StartsWith('/') || root.Length > 512 ||
                    !root[1..].Split('/').All(names.PortableName) || section["HostKeySha256"] is not { } pin ||
                    !ValidPin(pin) || !int.TryParse(section["Port"] ?? "22", out var port) || port is < 1 or > 65535 ||
                    !long.TryParse(section["MaxBytes"] ?? "67108864", out var limit) || limit is < 1 or > 8589934592)
                    continue;
                bool Allowed(string name) => bool.TryParse(section[name], out var allowed) && allowed;
                yield return new(section.Key, host, port, user, keyPath, pin, root, Allowed("AllowUpload"),
                    Allowed("AllowDownload"), Allowed("AllowReload"), Allowed("AllowSiteSelection"), limit);
            }
        }
        finally
        {
            logger.LogTrace("ManagedSshService.Profiles enumeration ended.");
        }
    }

    private bool ValidPin(string pin)
    {
        try
        {
            return pin.Length == 50 && pin.StartsWith("SHA256:", StringComparison.Ordinal) &&
        Convert.TryFromBase64String(pin[7..] + "=", new byte[32], out var size) && size == 32;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ManagedSshService.ValidPin failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public SshOperationPlan? Prepare(SshOperation operation, string profile, string revision, string? check, string? file, string? sha256)
    {
        try
        {
            var target = Profiles().SingleOrDefault(p => p.Alias == profile && p.Revision == revision);
            if (target is null) return null;
            var valid = operation switch
            {
                SshOperation.Status => check is "nginx" or "apache2" or "plesk" && file is null && sha256 is null,
                SshOperation.ReloadNginx => target.AllowReload && check is null && file is null && sha256 is null,
                SshOperation.SelectSite => target.AllowSiteSelection && check is null && file is null &&
                    sha256 is { Length: 64 } && sha256.All(char.IsAsciiHexDigit),
                SshOperation.List => check is null && file is null && sha256 is null,
                SshOperation.Upload or SshOperation.Download =>
                    (operation == SshOperation.Upload ? target.AllowUpload : target.AllowDownload) &&
                    check is null && names.PortableName(file) && sha256 is { Length: 64 } && sha256.All(char.IsAsciiHexDigit),
                _ => false
            };
            return valid ? new(target, operation, check, file, sha256?.ToUpperInvariant()) : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ManagedSshService.Prepare failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<object> ExecuteAsync(SshOperationPlan plan, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(plan.Operation is SshOperation.Upload or SshOperation.Download
                ? TimeSpan.FromMinutes(30) : TimeSpan.FromSeconds(45));
            var ct = deadline.Token;
            var target = plan.Target;
            if (plan.Operation is SshOperation.Status or SshOperation.ReloadNginx or SshOperation.SelectSite)
                return new SshStatus(target.Alias, plan.Check ?? (plan.Operation == SshOperation.SelectSite ? "site-selection" : "reload-nginx"),
                    await transport.RunAsync(plan, ct).ConfigureAwait(false));

            if (plan.Operation == SshOperation.List)
            {
                using var listing = await transport.OpenAsync(target, ct).ConfigureAwait(false);
                return await listing.ListAsync(ct).ConfigureAwait(false);
            }

            var upload = plan.Operation == SshOperation.Upload;
            var directory = Path.GetFullPath(paths.GetLayout().UserDataRoot);
            foreach (var segment in new[] { "SshExchange", target.Alias, upload ? "outbox" : "inbox" })
            {
                directory = Path.Combine(directory, segment);
                if ((File.GetAttributes(directory) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw new IOException("A staging directory is missing or linked.");
            }
            var name = plan.File!;
            var local = Path.Combine(directory, name);
            var temporary = $".localgpt-{Guid.NewGuid():N}.part";
            long bytes;
            if (upload)
            {
                if ((File.GetAttributes(local) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                    string.Equals(local, Path.GetFullPath(target.PrivateKeyPath), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Refused local file.");
                await using var input = File.Open(local, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length > target.MaxBytes) throw new IOException("File exceeds profile limit.");
                bytes = await VerifiedCopyAsync(input, Stream.Null, plan, ct).ConfigureAwait(false);
                input.Position = 0;
                using var remote = await transport.OpenAsync(target, ct).ConfigureAwait(false);
                var created = false;
                try
                {
                    await using (var output = await remote.CreateAsync(temporary, ct).ConfigureAwait(false))
                    {
                        created = true;
                        await VerifiedCopyAsync(input, output, plan, ct).ConfigureAwait(false);
                    }
                    await using (var stored = await remote.OpenReadAsync(temporary, ct).ConfigureAwait(false))
                        await VerifiedCopyAsync(stored, Stream.Null, plan, ct).ConfigureAwait(false);
                    await remote.CommitAsync(temporary, name, ct).ConfigureAwait(false);
                    created = false;
                }
                finally
                {
                    if (created)
                    {
                        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        try { await remote.DiscardAsync(temporary, cleanup.Token).ConfigureAwait(false); }
                        catch (Exception) { logger.LogWarning("A remote staging file may require cleanup on {Profile}.", target.Alias); }
                    }
                }
            }
            else
            {
                if (File.Exists(local) || Directory.Exists(local)) throw new IOException("Destination exists.");
                using var remote = await transport.OpenAsync(target, ct).ConfigureAwait(false);
                await using var input = await remote.OpenReadAsync(name, ct).ConfigureAwait(false);
                var pending = Path.Combine(directory, temporary);
                var created = false;
                try
                {
                    await using (var output = File.Open(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        bytes = await VerifiedCopyAsync(input, output, plan, ct).ConfigureAwait(false);
                    }
                    ct.ThrowIfCancellationRequested();
                    File.Move(pending, local, overwrite: false);
                    created = false;
                }
                finally { if (created) File.Delete(pending); }
            }
            return new SftpReceipt(target.Alias, name, bytes, plan.Sha256!);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ManagedSshService.ExecuteAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<long> VerifiedCopyAsync(Stream input, Stream output, SshOperationPlan plan, CancellationToken token)
    {
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long size = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                size += read;
                if (size > plan.Target.MaxBytes) throw new IOException("File exceeds profile limit.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            }
            if (Convert.ToHexString(hash.GetHashAndReset()) != plan.Sha256) throw new IOException("Checksum mismatch.");
            return size;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ManagedSshService.VerifiedCopyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

internal sealed class SshFilePolicy(ILogger<SshFilePolicy> diagnosticLogger)
{
    internal bool PortableName(string? name)
    {
        try
        {
            if (name is not { Length: > 0 and <= 144 } || !char.IsAsciiLetterOrDigit(name[0]) || name.EndsWith('.') ||
                !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) return false;
            var stem = name.Split('.')[0].ToUpperInvariant();
            return stem is not ("CON" or "NUL" or "PRN" or "AUX") &&
                !(stem.Length == 4 && stem[..3] is "COM" or "LPT" && char.IsAsciiDigit(stem[3]));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshFilePolicy.PortableName failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
