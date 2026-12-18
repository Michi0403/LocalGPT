using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.Interfaces;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

if (args is ["--learning-counts", var database])
{
    await using var db = QualificationDatabase.OpenReadOnly(database);
    var observations = await db.CouncilLearningEvidence.LongCountAsync();
    var graded = await db.CouncilLearningEvidence.LongCountAsync(x => x.Passed.HasValue);
    var records = await db.NutsNeuralRecords.LongCountAsync();
    var decisions = await db.CouncilLearningDecisions.LongCountAsync();
    Console.WriteLine($"Observations {observations}, graded {graded}, neural records {records}, learning decisions {decisions}.");
    return 0;
}

if (args is ["--learning-inventory", var profileDatabase])
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    await using var db = QualificationDatabase.OpenReadOnly(profileDatabase);
    var counts = await LearningInventory.ReadAsync(db, timeout.Token);
    Console.WriteLine($"Consent records {counts.Consent}, committed sources {counts.Sources}, guest training plans {counts.GuestPlans}, guest verdicts {counts.GuestVerdicts}.");
    Console.WriteLine($"Workbook proposals {counts.Proposals}, typed cells {counts.TypedCells}, original balances {counts.Balances}, ungraded readbacks {counts.ReceiverEffects}.");
    Console.WriteLine($"Policies {counts.Policies}, trials {counts.Trials}. Counts alone do not qualify a dataset.");
    return 0;
}

if (args is ["--handoff-suite", var workspace])
{
    await CouncilReviewRecovery.RunAsync(workspace);
    return 0;
}

if (args.Length == 0 || args is ["--passages" or "--passages-github" or "--companion"])
{
    var profile = Directory.CreateTempSubdirectory("localgpt-wire-test-");
    try
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(Program).Assembly.Location);
        if (args.Length != 0) start.ArgumentList.Add(args[0]);
        start.ArgumentList.Add(profile.FullName);
        // Foundation resolves macOS Application Support from its fixed user home.
        if (OperatingSystem.IsMacOS())
            start.Environment["CFFIXED_USER_HOME"] = profile.FullName;
        foreach (var name in new[] { "LOCALAPPDATA", "APPDATA", "USERPROFILE", "HOME", "XDG_DATA_HOME" })
            start.Environment[name] = profile.FullName;
        start.Environment["LocalGptDatabase__Path"] = Path.Combine(profile.FullName, "qa.db");
        start.Environment["DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE"] = "false";
        start.Environment["DOTNET_USE_POLLING_FILE_WATCHER"] = "1";
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Could not start the isolated test.");
        await child.WaitForExitAsync();
        return child.ExitCode;
    }
    finally
    {
        profile.Delete(recursive: true);
    }
}

var workbookAudit = args is ["--paired-workbook-audit", _, _, "memory" or "no-memory", "balance-match" or "balance-revise"];
var pairedWorkbook = workbookAudit || args is ["--paired-workbook-goal", _, _, "memory" or "no-memory"] or
    ["--paired-workbook-goal", _, _, "memory" or "no-memory", "encoded-override" or "balance-match" or "balance-revise"];
var inspectSchedule = args is ["--inspect-stock-schedule", _];
var workbookRecoveryOnly = pairedWorkbook || inspectSchedule || args is ["--workbook-goal-recovery", _];
var guestRevision = args is ["--guest-revision" or "--guest-revision-replay", _];
var planningOutcome = args is ["--planning-outcome", _];
var draftTrial = args is ["--draft-trial" or "--draft-trial-replay" or "--draft-trial-decline" or "--draft-trial-declined"
    or "--handoff-review" or "--handoff-card" or "--handoff-resume" or "--handoff-refuse"
    or "--handoff-used" or "--handoff-conflict" or "--handoff-abort-action" or "--handoff-abort-feedback"
    or "--handoff-retry", _];
var workbookOrder = args is ["--workbook-order-request" or "--workbook-order-interrupt" or "--workbook-order-reopen" or "--workbook-order-declined", _];
var graftWire = workbookOrder || args is ["--graft-video-create" or "--graft-video-replay" or "--story-status-read" or "--story-status-replay", _];
var sshFixture = args is ["--ssh" or "--ssh-loopback", _];
var companionFixture = args is ["--companion", _];
var passageFixture = args is ["--passages" or "--passages-github", _];
var root = Path.GetFullPath(companionFixture || passageFixture || sshFixture || workbookRecoveryOnly || guestRevision || planningOutcome || draftTrial || graftWire ? args[1] : args.Single());
var profileRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
    Environment.SpecialFolderOption.DoNotVerify);
if (!UnderProfile(root, profileRoot))
    throw new InvalidOperationException("The operating system did not select the disposable test profile.");

await using var app = LocalGPT.Program.BuildWebApp([]);
if (companionFixture)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
    await CompanionFixture.CheckAsync(app.Services);
    await MeetingHistoryFixture.CheckAsync(scope.ServiceProvider, root);
    await ArchitectureProjectionFixture.SeedAsync(scope.ServiceProvider, root);
    await CheckFinalLogAsync(app.Services);
    return 0;
}
if (inspectSchedule)
{
    await new WorkbookGoalRecovery().ReopenWorkbookScheduleAsync(app.Services, root);
    await CheckFinalLogAsync(app.Services);
    return 0;
}
if (passageFixture)
{
    await new LearnBasePassages().RunAsync(app.Services, root, args[0] == "--passages-github");
    await CheckFinalLogAsync(app.Services);
    return 0;
}
if (sshFixture)
{
    if (args[0] == "--ssh-loopback") await ManagedSshFixture.LoopbackAsync(app.Services, root);
    else
    {
        await ManagedSshFixture.RunAsync(app.Services, root);
        await McpApprovalFixture.CheckAsync(app.Services, root);
        await CompanionFixture.CheckAsync(app.Services);
        if (Environment.GetEnvironmentVariable("LocalGPT__McpGateway__SpecialistOnly") == "true")
            await SpecialistGatewayFixture.CheckAsync(app.Services);
    }
    await CheckFinalLogAsync(app.Services);
    return 0;
}
if (draftTrial)
{
    await new CouncilPlanningOutcome().VerifyTrialAsync(app.Services, root, args[0]);
    await CheckFinalLogAsync(app.Services);
    return 0;
}
if (planningOutcome)
{
    await new CouncilPlanningOutcome().VerifyAsync(app.Services);
    await CheckFinalLogAsync(app.Services);
    return 0;
}
if (graftWire)
{
    if (args[0] is "--workbook-order-reopen" or "--workbook-order-declined")
        await new WorkbookGoalRecovery().ReopenOrderAsync(app.Services, root, args[0] == "--workbook-order-declined");
    else
        await GraftWireSender.VerifyAsync(app.Services, root, args[0].EndsWith("-replay", StringComparison.Ordinal), Totp,
            args[0].StartsWith("--story-status-", StringComparison.Ordinal), workbookOrder, args[0] == "--workbook-order-interrupt");
    await CheckFinalLogAsync(app.Services);
    return 0;
}
if (guestRevision)
{
    await new CouncilGuestRevision().VerifyAsync(app.Services, args[0] == "--guest-revision-replay");
    await CheckFinalLogAsync(app.Services);
    return 0;
}
if (workbookRecoveryOnly)
{
    await new WorkbookGoalRecovery().VerifyAsync(app.Services, pairedWorkbook ? args[2] : null,
        saveToMemory: !pairedWorkbook || args[3] == "memory", variant: pairedWorkbook && args.Length == 5 ? args[4] : "",
        auditProfile: workbookAudit ? root : null);
    await CheckFinalLogAsync(app.Services);
    return 0;
}
var security = app.Services.GetRequiredService<IOneWireRuntimeSecurityService>();
var codec = app.Services.GetRequiredService<IOneWireEnvelopeCodec>();
var status = await security.GetStatusAsync();
if (status.HasSecret || !UnderProfile(root, status.SecretPath))
    throw new InvalidOperationException("An empty, isolated signing identity is required.");

await security.EnsureCreatedAsync();
var ticket = await security.CreatePairingTicketAsync(TimeSpan.FromMinutes(5));
var uri = new Uri(await security.GetOtpAuthUriAsync());
var encodedSeed = QueryHelpers.ParseQuery(uri.Query)["secret"].ToString();
var request = new OneWireTrustEstablishmentRequest { Ticket = ticket, MfaCode = Totp(encodedSeed), ValidForMinutes = 5 };
if (!await security.EstablishTrustAsync(request))
    throw new InvalidOperationException("Fixture enrollment failed.");

var originalTrust = (await security.GetTrustedPeersAsync()).Single();
if (await security.RenewTrustAsync(ticket.PeerId, ticket.Fingerprint, "invalid", 10080) ||
    await security.RenewTrustAsync(ticket.PeerId, new string('0', 64), Totp(encodedSeed), 10080))
    throw new InvalidOperationException("Renewal accepted invalid MFA or a different key fingerprint.");
if ((await security.GetTrustedPeersAsync()).Single().ValidUntilUtc != originalTrust.ValidUntilUtc)
    throw new InvalidOperationException("Rejected renewal changed the saved expiry.");
if (!await security.RenewTrustAsync(ticket.PeerId, ticket.Fingerprint, Totp(encodedSeed), 10080))
    throw new InvalidOperationException("The saved binding could not be renewed without a new ticket.");
var renewedTrust = (await security.GetTrustedPeersAsync()).Single();
if (renewedTrust.ValidUntilUtc < DateTimeOffset.UtcNow.AddDays(6) ||
    renewedTrust.MfaVerifiedUntilUtc != renewedTrust.ValidUntilUtc ||
    renewedTrust.KeyAgreementPublicKey != originalTrust.KeyAgreementPublicKey ||
    renewedTrust.SigningPublicKey != originalTrust.SigningPublicKey)
    throw new InvalidOperationException("Seven-day renewal did not preserve the saved keys and update both expiries.");

foreach (var (human, automatic, expected) in new[]
{
    (false, false, OneWireInteractionKind.None), (true, false, OneWireInteractionKind.Human),
    (false, true, OneWireInteractionKind.Automated), (true, true, OneWireInteractionKind.HumanAndAutomated)
})
{
    var envelope = new OneWireEnvelope
    {
        SourcePeerId = ticket.PeerId, TargetPeerId = ticket.PeerId,
        MessageType = OneWireMessageType.Invoke, CapabilityKey = "fixture.document",
        RequiresHumanInteractionOnTargetSystem = human, RequiresAutomatedInteractionOnTargetSystem = automatic,
        Properties = new() { ["marker"] = JsonSerializer.SerializeToElement("round trip") }
    };
    await security.ProtectOutgoingAsync(envelope);
    var frame = codec.Serialize(envelope);
    var received = codec.DeserializeAndValidate(frame);
    await security.UnprotectIncomingAsync(received);
    if (received.SecurityMode != OneWireSecurityMode.EncryptedAndSigned || received.InteractionKind != expected
        || received.UserConfirmed || received.Properties?["marker"].GetString() != "round trip")
        throw new InvalidOperationException($"Failed {expected} signed round trip or changed approval.");

    var changed = codec.DeserializeAndValidate(frame);
    changed.UserConfirmed = true;
    try { await security.UnprotectIncomingAsync(changed); }
    catch (CryptographicException) { continue; }
    throw new InvalidOperationException("The receiver accepted a changed approval field.");
}
Console.WriteLine("Passed four signed interaction modes. Changed approval rejected for every mode.");
await CouncilSpoolerShutdown.VerifyAsync(app.Services);
await CouncilResultDisposition.VerifyAsync(app.Services);
await new CouncilMemoryPreferences().VerifyAsync(app.Services, ticket.PeerId);
await ReviewQueuePresentation.VerifyControlsAsync(app.Services);
if (!await security.RevokeTrustAsync(ticket.PeerId) ||
    await security.RenewTrustAsync(ticket.PeerId, ticket.Fingerprint, Totp(encodedSeed), 10080))
    throw new InvalidOperationException("Revoked trust could be restored by renewal.");
Console.WriteLine("Passed saved-key 1-Wire renewal, seven-day validity, and rejection of invalid MFA, changed fingerprints and revoked trust.");
await CheckFinalLogAsync(app.Services);
return 0;

static async Task CheckFinalLogAsync(IServiceProvider services)
{
    const string category = "QA.OneWire.FinalFlush";
    var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(category);
    var drain = services.GetServices<IHostedService>().OfType<DatabaseLoggerShutdown>().Single();
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var marker = Guid.NewGuid().ToString("N");
    logger.LogWarning("Final test record {Marker}", marker);
    await drain.StopAsync(timeout.Token);
    await drain.StopAsync(timeout.Token);
    await using var db = await services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>()
        .CreateDbContextAsync(timeout.Token);
    if (await db.ApplicationLogs.CountAsync(row => row.Category == category && row.Message.Contains(marker), timeout.Token) != 1)
        throw new InvalidOperationException("The final queued record was missing or duplicated after shutdown.");
    Console.WriteLine("Passed database logger final record persistence and repeated shutdown.");
}

static bool UnderProfile(string root, string path)
{
    if (string.IsNullOrEmpty(path)) return false;
    var relative = Path.GetRelativePath(root, path);
    return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar);
}

static string Totp(string encodedSeed)
{
    const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    var seed = new List<byte>();
    var bits = 0;
    uint buffer = 0;
    foreach (var ch in encodedSeed.TrimEnd('='))
    {
        var digit = alphabet.IndexOf(ch);
        if (digit < 0) throw new FormatException("Unexpected authenticator encoding.");
        buffer = (buffer << 5) | (uint)digit;
        bits += 5;
        if (bits < 8) continue;
        bits -= 8;
        seed.Add((byte)(buffer >> bits));
    }
    Span<byte> time = stackalloc byte[8];
    BinaryPrimitives.WriteInt64BigEndian(time, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
    var digest = HMACSHA1.HashData(seed.ToArray(), time);
    var offset = digest[^1] & 15;
    var value = BinaryPrimitives.ReadInt32BigEndian(digest.AsSpan(offset)) & 0x7fffffff;
    return (value % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
}
