using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Controller;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed class ManagedSshFixture : ISshTransport, IStagedSftpSession
{
    private readonly Dictionary<string, MemoryStream> files = [];
    private bool corrupt;
    private int opened;

    public static async Task LoopbackAsync(IServiceProvider root, string profile)
    {
        await using var scope = root.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var paths = scope.ServiceProvider.GetRequiredService<ILocalGptApplicationPathService>();
        var section = new ConfigurationManager();
        var config = section.GetSection("Ssh:Profiles:fixture");
        config["Host"] = "127.0.0.1";
        config["UserName"] = "fixture";
        var fixture = Environment.GetEnvironmentVariable("LocalGptSshFixture") ?? profile;
        config["PrivateKeyPath"] = Path.Combine(fixture, "fixture.key");
        config["Port"] = File.ReadAllText(Path.Combine(fixture, "port"));
        config["RemoteRoot"] = "/stage";
        config["AllowUpload"] = config["AllowDownload"] = "true";
        config["HostKeySha256"] = File.ReadAllText(Path.Combine(fixture, "pin"));
        var policy = new SshFilePolicy();
        var transport = new SshNetTransport(policy, scope.ServiceProvider.GetRequiredService<IPlatformRuntimeService>());
        var service = new ManagedSshService(section, paths, transport, policy, NullLogger<ManagedSshService>.Instance);
        const string file = "sample.zip";
        var sample = "public fixture"u8.ToArray();
        var digest = Convert.ToHexString(SHA256.HashData(sample));
        SshOperationPlan Plan(SshOperation op) => service.Prepare(op, "fixture", service.Targets().Single().Revision,
            op == SshOperation.Status ? "nginx" : null, op is SshOperation.Download or SshOperation.Upload ? file : null,
            op is SshOperation.Download or SshOperation.Upload ? digest : null)!;
        var check = Plan(SshOperation.Status);
        var otherPin = "SHA256:" + Convert.ToBase64String(new byte[32]).TrimEnd('=');
        try
        {
            await service.ExecuteAsync(check with { Target = check.Target with { HostKeySha256 = otherPin } }, default);
            throw new InvalidDataException("A differently pinned session succeeded.");
        }
        catch (Renci.SshNet.Common.SshConnectionException) { }
        Require(await service.ExecuteAsync(check, default) is SshStatus { ExitStatus: 0 }, "Pinned session.");
        var directory = Path.Combine(paths.GetLayout().UserDataRoot, "SshExchange", "fixture");
        Require(Path.GetFullPath(directory).StartsWith(Path.GetFullPath(profile) + Path.DirectorySeparatorChar), "Test profile escape");
        var outbox = Directory.CreateDirectory(Path.Combine(directory, "outbox"));
        var inbox = Directory.CreateDirectory(Path.Combine(directory, "inbox"));
        await File.WriteAllBytesAsync(Path.Combine(outbox.FullName, file), sample);
        await service.ExecuteAsync(Plan(SshOperation.Upload), default);
        await Fails(() => service.ExecuteAsync(Plan(SshOperation.Upload), default));
        var entries = (IReadOnlyList<SftpEntry>)await service.ExecuteAsync(Plan(SshOperation.List), default);
        Require(entries.Count == 1 && entries[0] == new SftpEntry(file, sample.Length), "Unexpected listed file.");
        await Fails(() => service.ExecuteAsync(Plan(SshOperation.Download) with { File = "linked.zip" }, default));
        var list = Plan(SshOperation.List);
        await Fails(() => service.ExecuteAsync(list with { Target = list.Target with { RemoteRoot = "/linked" } }, default));
        await service.ExecuteAsync(Plan(SshOperation.Download), default);
        Require(File.ReadAllBytes(Path.Combine(inbox.FullName, file)).SequenceEqual(sample), "Round-trip mismatch.");
        Console.WriteLine("Passed SSH.NET loopback pin mismatch, pinned command, SFTP listing, upload, readback, duplicate refusal, linked file and root refusal and download.");
    }

    public static async Task RunAsync(IServiceProvider root, string profile)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var config = services.GetRequiredService<IConfiguration>();
        var section = config.GetSection("Ssh:Profiles:fixture");
        section["Host"] = "fixture.invalid";
        section["UserName"] = "stage";
        section["PrivateKeyPath"] = Path.Combine(profile, "nonexistent-fixture-key");
        section["RemoteRoot"] = "/stage";
        section["MaxBytes"] = "32";
        section["AllowUpload"] = section["AllowDownload"] = "true";
        var policy = new SshFilePolicy();
        var fake = new ManagedSshFixture();
        var paths = services.GetRequiredService<ILocalGptApplicationPathService>();
        var local = new ManagedSshService(config, paths, fake, policy, NullLogger<ManagedSshService>.Instance);
        Require(!local.Targets().Any(x => x.Profile == "fixture"), "Unpinned host");
        var pin = "SHA256:" + Convert.ToBase64String(SHA256.HashData("host"u8)).TrimEnd('=');
        section["HostKeySha256"] = pin;
        var transport = new SshNetTransport(policy, services.GetRequiredService<IPlatformRuntimeService>());
        Require(transport.MatchesHostKey(pin, "host"u8.ToArray()) && !transport.MatchesHostKey(pin, "other"u8.ToArray()), "Pin check");
        var target = local.Targets().Single(x => x.Profile == "fixture");
        var revision = target.Revision;
        var client = services.GetRequiredService<IDxAiFunctionServiceClient>();
        var ssh = new SshController(client);
        var sftp = new SftpController(client);
        var aliases = await ssh.ProfilesAsync(default);
        var projection = JsonSerializer.Serialize(aliases.Value);
        Require(aliases.Succeeded && projection.Contains(revision) && !projection.Contains("fixture.invalid") &&
            !projection.Contains("nonexistent-fixture-key") && !projection.Contains(pin), "Credential-free alias metadata");
        var remote = client.GetFunctions().Where(x => x.Name.StartsWith("sftp.") || x.Name.StartsWith("ssh.")).ToArray();
        Require(remote.Length == 7 && remote.Single(x => x.SupportsAutomaticInvocation).Name == "ssh.profiles" &&
            remote.Where(x => x.Name != "ssh.profiles").All(x => x.RequiresHumanConfirmation && x.SupportsDeferredApprovalRequest), "DX descriptors");
        var team = await services.GetRequiredService<ICouncilTeamConfigurationService>().FindTeamAsync("ssh-sftp-operations");
        Require(team?.Roles.Any(x => x.Role == "SSH and SFTP protocol expert") == true, "Missing Council expert");
        var valid = JsonSerializer.SerializeToElement(new { profile = "fixture", revision });
        var bad = await ssh.StatusAsync(JsonSerializer.SerializeToElement(new { profile = "fixture", revision, check = "arbitrary" }), default);
        Require(bad.Status == "InvalidParameters" && (await ssh.ReloadAsync(valid, default)).Status == "InvalidParameters", "Unsafe remote input");
        var selection = JsonSerializer.SerializeToElement(new { profile = "fixture", revision, sha256 = new string('A', 64) });
        Require((await ssh.SelectSiteAsync(selection, default)).Status == "InvalidParameters", "Selection enabled by default");
        section["AllowSiteSelection"] = "true";
        var changed = local.Targets().Single(x => x.Profile == "fixture");
        Require(local.Prepare(SshOperation.SelectSite, "fixture", changed.Revision, null, null, new string('A', 63) + ";") == null &&
            local.Prepare(SshOperation.SelectSite, "fixture", changed.Revision, null, null, new string('a', 64))?.Sha256 == new string('A', 64),
            "Noncanonical or invalid selector");
        section["AllowSiteSelection"] = "false";
        var registry = services.GetRequiredService<IDxAiFunctionRegistry>();
        var forged = await registry.InvokeAsync("sftp.list", new() { Parameters = valid, UserConfirmed = true, AutomaticInvocation = true });
        Require(forged.Status == "HumanApprovalPending" && forged.HandlerDispatched != true, "Forged confirmation " + forged.Status);
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = factory.CreateDbContext();
        var card = await db.HumanCollaborationRequests.AsNoTracking().SingleAsync(x => x.OperationKey == "dxai.function.sftp.list");
        Require(card.Description.Contains(revision) && card.ConsumeApproval && card.ApprovalReuseScope == HumanApprovalReuseScope.ExactRequestOnce,
            "Initial approval scope");
        using (services.GetRequiredService<ILocalHumanInteractionContext>().PushHumanInteraction(
            Guid.NewGuid(), "Fixture reviewer", "Decision test", card.CorrelationId, Guid.NewGuid()))
        {
            var declined = await services.GetRequiredService<IHumanCollaborationService>().ResolveRequestAsync(card.Id,
                new HumanDecisionSubmission(false, "", "Fixture decline", HumanApprovalReuseScope.PersistentUntilChanged, false));
            Require(declined is { ConsumeApproval: true, ApprovalReuseScope: HumanApprovalReuseScope.ExactRequestOnce }, "Reuse scope");
        }
        var repeat = await registry.InvokeAsync("sftp.list", new() { Parameters = valid });
        Require(repeat.Status == "HumanApprovalDeclined" && repeat.HandlerDispatched != true, "Decline " + repeat.Status);
        section["Host"] = "changed.invalid";
        Require((await sftp.ListAsync(valid, default)).Status == "InvalidParameters", "Changed host");
        section["Host"] = "fixture.invalid";
        Console.WriteLine("Passed SSH profiles, host pins, Council specialist, seven descriptors, controllers, forged approval, decline and changed target.");

        var data = "public fixture"u8.ToArray();
        var digest = Convert.ToHexString(SHA256.HashData(data));
        foreach (var name in new[] { "../x", "/tmp/file", "a/b", @"a\b", "CON.txt", ".hidden", "file:stream", "x\n" })
            Require(local.Prepare(SshOperation.Upload, "fixture", revision, null, name, digest) is null, "Path validation");
        var directory = Path.Combine(paths.GetLayout().UserDataRoot, "SshExchange", "fixture");
        Require(Path.GetFullPath(directory).StartsWith(Path.GetFullPath(profile) + Path.DirectorySeparatorChar), "Test profile escape");
        var outbox = Directory.CreateDirectory(Path.Combine(directory, "outbox"));
        var inbox = Directory.CreateDirectory(Path.Combine(directory, "inbox"));
        const string file = "site.zip";
        var path = Path.Combine(outbox.FullName, file);
        var upload = local.Prepare(SshOperation.Upload, "fixture", revision, null, file, digest)!;
        var download = local.Prepare(SshOperation.Download, "fixture", revision, null, file, digest)!;
        await File.WriteAllBytesAsync(path, new byte[33]);
        await Fails(() => local.ExecuteAsync(upload, default));
        await File.WriteAllBytesAsync(path, data);
        await Fails(() => local.ExecuteAsync(upload with { Sha256 = new string('A', 64) }, default));
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(Path.Combine(outbox.FullName, "alias.zip"), path);
            await Fails(() => local.ExecuteAsync(upload with { File = "alias.zip" }, default));
        }
        Require(fake.opened == 0, "Connected before local verification");
        fake.corrupt = true;
        await Fails(() => local.ExecuteAsync(upload, default));
        Require(fake.files.Count == 0, "Failed verification left remote staging data");
        fake.corrupt = false;
        Require(await local.ExecuteAsync(upload, default) is SftpReceipt { Sha256: var actual } && actual == digest, "Upload receipt");
        await Fails(() => local.ExecuteAsync(upload, default));
        Require(fake.files.Count == 1, "Overwrote file or leaked remote partial");
        fake.corrupt = true;
        await Fails(() => local.ExecuteAsync(download, default));
        Require(inbox.GetFiles().Length == 0, "Failed download left local staging data");
        fake.corrupt = false;
        await local.ExecuteAsync(download, default);
        await Fails(() => local.ExecuteAsync(download, default));
        Require(File.ReadAllBytes(Path.Combine(inbox.FullName, file)).SequenceEqual(data), "Download contents");
        try { await local.ExecuteAsync(upload, new CancellationToken(true)); throw new InvalidDataException("Missed cancellation"); }
        catch (OperationCanceledException) { }
        Console.WriteLine("Passed offline SFTP round trip, traversal, limits, checksum, link, no overwrite, readback, cleanup and cancellation.");
    }

    private static void Require(bool good, string message) { if (!good) throw new InvalidDataException(message); }
    private static async Task Fails(Func<Task<object>> action)
    {
        try { await action(); }
        catch (IOException) { return; }
        throw new InvalidDataException("Expected a refused transfer.");
    }

    public Task<int?> RunAsync(SshOperationPlan plan, CancellationToken token) => throw new NotSupportedException();
    public Task<IStagedSftpSession> OpenAsync(SshProfile target, CancellationToken token)
    {
        opened++;
        return Task.FromResult<IStagedSftpSession>(this);
    }
    public Task<IReadOnlyList<SftpEntry>> ListAsync(CancellationToken token) => throw new NotSupportedException();
    public Task<Stream> OpenReadAsync(string name, CancellationToken token) =>
        Task.FromResult<Stream>(new MemoryStream(corrupt ? [42] : files[name].ToArray()));
    public Task<Stream> CreateAsync(string name, CancellationToken token)
    {
        files.Add(name, new MemoryStream());
        return Task.FromResult<Stream>(files[name]);
    }
    public Task CommitAsync(string temporary, string name, CancellationToken token)
    {
        if (!files.TryAdd(name, files[temporary])) throw new IOException();
        files.Remove(temporary);
        return Task.CompletedTask;
    }
    public Task DiscardAsync(string temporary, CancellationToken token)
    {
        files.Remove(temporary);
        return Task.CompletedTask;
    }
    public void Dispose() { }
}
