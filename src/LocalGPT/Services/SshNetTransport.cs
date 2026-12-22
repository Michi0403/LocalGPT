using System.Security.Cryptography;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Renci.SshNet;

namespace LocalGPT.Services;

/// <summary>Executes approved SSH operations through SSH.NET.</summary>
internal sealed class SshNetTransport(ILogger<SshNetTransport> diagnosticLogger, SshFilePolicy names, IPlatformRuntimeService platform) : ISshTransport
{
    internal bool MatchesHostKey(string pin, byte[] presented)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(pin[7..] + "="), SHA256.HashData(presented));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshNetTransport.MatchesHostKey failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private PrivateKeyFile ReadKey(SshProfile target)
    {
        try
        {
            var file = new FileInfo(target.PrivateKeyPath);
            if (!file.Exists || file.Length is < 1 or > 65536 || file.LinkTarget is not null ||
                (platform.ToolchainPlatform != ToolchainPlatformKind.Windows && ((int)file.UnixFileMode & 0x3f) != 0))
                throw new IOException("A private operator key is required.");
            return new PrivateKeyFile(file.FullName);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshNetTransport.ReadKey failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task ConnectAsync(BaseClient client, SshProfile target, CancellationToken token)
    {
        try
        {
            client.ConnectionInfo.Timeout = TimeSpan.FromSeconds(15);
            client.HostKeyReceived += (_, args) =>
            {
                args.CanTrust = false;
                args.CanTrust = MatchesHostKey(target.HostKeySha256, args.HostKey);
            };
            await client.ConnectAsync(token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshNetTransport.ConnectAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<int?> RunAsync(SshOperationPlan plan, CancellationToken token)
    {
        try
        {
            var target = plan.Target;
            // Only exit status crosses the boundary. The release selector accepts a canonical digest as its only argument.
            var command = (plan.Operation, plan.Check) switch
            {
                (SshOperation.Status, "nginx") => "/usr/bin/systemctl is-active --quiet nginx",
                (SshOperation.Status, "apache2") => "/usr/bin/systemctl is-active --quiet apache2",
                (SshOperation.Status, "plesk") => "/usr/sbin/plesk version",
                (SshOperation.SelectSite, null) when target.AllowSiteSelection && plan.Sha256 is { Length: 64 } digest &&
                    digest.All(char.IsAsciiHexDigitUpper) =>
                    "/usr/bin/dotnet /srv/localgpt-site/bin/LocalGPT.SiteDeployment.dll select " + digest,
                (SshOperation.ReloadNginx, null) when target.AllowReload =>
                    "/usr/sbin/nginx -t && /usr/bin/systemctl reload nginx",
                _ => throw new InvalidOperationException()
            };
            using var key = ReadKey(target);
            using var client = new SshClient(target.Host, target.Port, target.UserName, key);
            await ConnectAsync(client, target, token).ConfigureAwait(false);
            using var action = client.CreateCommand("(" + command + ") </dev/null >/dev/null 2>&1");
            action.CommandTimeout = TimeSpan.FromSeconds(20);
            await action.ExecuteAsync(token).ConfigureAwait(false);
            return action.ExitStatus;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SshNetTransport.RunAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<IStagedSftpSession> OpenAsync(SshProfile target, CancellationToken token)
    {
        var key = ReadKey(target);
        SftpClient? client = null;
        try
        {
            client = new SftpClient(target.Host, target.Port, target.UserName, key) { OperationTimeout = TimeSpan.FromSeconds(30) };
            await ConnectAsync(client, target, token).ConfigureAwait(false);
            var current = string.Empty;
            foreach (var segment in target.RemoteRoot[1..].Split('/'))
            {
                current += "/" + segment;
                var directory = await client.GetAsync(current, token).ConfigureAwait(false);
                if (directory.FullName != current || directory.IsSymbolicLink || !directory.IsDirectory) throw new IOException("Invalid staging root.");
            }
            return new Session(client, key, current, names);
        }
        catch
        {
            diagnosticLogger.LogError("SshNetTransport.OpenAsync failed.");

            client?.Dispose();
            key.Dispose();
            throw;
        }
    }

    private sealed class Session(SftpClient client, PrivateKeyFile key, string root, SshFilePolicy filePolicy) : IStagedSftpSession
    {
        public void Dispose()
        {
            client.Dispose();
            key.Dispose();
        }

        public async Task<IReadOnlyList<SftpEntry>> ListAsync(CancellationToken token)
        {
            var files = new List<SftpEntry>();
            var inspected = 0;
            await foreach (var item in client.ListDirectoryAsync(root, token).ConfigureAwait(false))
            {
                if (++inspected > 1024) throw new IOException("Too many directory entries.");
                if (item.IsRegularFile && !item.IsSymbolicLink && filePolicy.PortableName(item.Name))
                    files.Add(new(item.Name, item.Length));
            }
            return files.OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
        }

        public async Task<Stream> OpenReadAsync(string name, CancellationToken token)
        {
            var path = root + "/" + name;
            var entry = await client.GetAsync(path, token).ConfigureAwait(false);
            if (entry.FullName != path || !entry.IsRegularFile || entry.IsSymbolicLink) throw new IOException("Expected a regular file.");
            return await client.OpenAsync(path, FileMode.Open, FileAccess.Read, token).ConfigureAwait(false);
        }

        public async Task<Stream> CreateAsync(string name, CancellationToken token) =>
            await client.OpenAsync(root + "/" + name, FileMode.CreateNew, FileAccess.Write, token).ConfigureAwait(false);

        public async Task CommitAsync(string temporary, string name, CancellationToken token)
        {
            var path = root + "/" + name;
            if (await client.ExistsAsync(path, token).ConfigureAwait(false)) throw new IOException("Destination exists.");
            // Standard SFTP rename rejects an existing destination. Never request posix-rename (replacement).
            await client.RenameFileAsync(root + "/" + temporary, path, token).ConfigureAwait(false);
        }

        public Task DiscardAsync(string temporary, CancellationToken token) =>
            client.DeleteFileAsync(root + "/" + temporary, token);
    }
}
