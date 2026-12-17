using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LocalGPT.Validation.Workspace;

internal sealed class WorkspaceChecks
{
    internal async Task RunAsync(string[] args)
    {
        bool IsPath(string value) => !string.IsNullOrWhiteSpace(value) && !value.StartsWith("--", StringComparison.Ordinal);
        if (args.Length > 3 || args.Length > 0 && !IsPath(args[0]) ||
            args.Length >= 2 && args[1] != "--portable-scenario" || args.Length == 3 && !IsPath(args[2]))
        {
            Console.Error.WriteLine("Supply --workspace [SCRATCH [--portable-scenario [PUBLISHER_DLL]]].");
            Environment.ExitCode = 2;
            return;
        }
        var portableScenario = args.Length >= 2;
        var prefix = portableScenario ? "LocalGPT-F00-" : "LocalGPT-F07-";
        var stage = args.Length == 0 ? Directory.CreateTempSubdirectory(prefix).FullName
            : Directory.CreateDirectory(Path.Combine(Path.GetFullPath(args[0]), prefix + Guid.NewGuid().ToString("N"))).FullName;
        Console.WriteLine("Fixture directory " + stage);
        var dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ??
            (OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe") : "dotnet");
        using var versionCheck = Process.Start(new ProcessStartInfo(dotnet, "--version")
        {
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
        }) ?? throw new InvalidOperationException("The selected SDK failed to start.");
        var version = (await versionCheck.StandardOutput.ReadToEndAsync()).Trim();
        await versionCheck.WaitForExitAsync();
        Require(versionCheck.ExitCode == 0 && Version.TryParse(version, out _), "Select an installed .NET SDK.");
        if (!Path.IsPathFullyQualified(dotnet))
            dotnet = Environment.GetEnvironmentVariable("PATH")!.Split(Path.PathSeparator).Select(root => Path.Combine(root, dotnet)).First(File.Exists);

        var registrations = new ServiceCollection();
        registrations.AddLogging();
        registrations.AddDbContextFactory<LocalGptMemoryDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(stage, "fixture.sqlite")}"));
        registrations.AddSingleton<IDatabaseInitializationService, FixtureDatabaseInitialization>();
        registrations.AddSingleton<ILocalGptRuntimePolicySeedDataService, LocalGptRuntimePolicySeedDataService>();
        registrations.AddSingleton<ILocalGptRuntimePolicyStoreService, LocalGptRuntimePolicyStoreService>();
        registrations.AddSingleton<ILocalGptRuntimePolicyDataService, LocalGptRuntimePolicyDataService>();
        registrations.AddSingleton<IJsonTextService, JsonTextService>();
        registrations.AddSingleton<IRegexEngineService, RegexEngineService>();
        registrations.AddSingleton<IRegexCompilationService, RegexCompilationService>();
        registrations.AddSingleton<IRegexPatternService, RegexPatternService>();
        registrations.AddSingleton<ISystemVariableDefinitionService, SystemVariableDefinitionService>();
        registrations.AddSingleton<ICouncilTextPatternDataService, CouncilTextPatternDataService>();
        registrations.AddSingleton<LocalGptCatalogService>();
        registrations.AddSingleton<CouncilRuntimeService>();
        registrations.AddSingleton<CouncilTextService>();
        registrations.AddSingleton<IPlatformRuntimeService>(OperatingSystem.IsWindows() ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService());
        registrations.AddSingleton<IArchivePackageService, ArchivePackageService>();
        registrations.AddSingleton<ChatUploadWorkspaceService>();
        registrations.AddSingleton<ProjectBuildArgumentTemplate>();
        registrations.AddSingleton<IArtifactBuildExecutor, ArtifactBuildExecutor>();
        registrations.AddSingleton<IBuildDiagnosticSummaryService, BuildDiagnosticSummaryService>();
        var fixtureSdk = new ProjectCompilerInstallation
        {
            Language = "DotNet", ExecutablePath = dotnet, Version = version, LastValidationSucceeded = true, IsEnabled = true, IsDefaultForLanguage = true
        };
        var maintenance = DispatchProxy.Create<IProjectMaintenanceService, FixturePorts>();
        ((FixturePorts)(object)maintenance).Sdk = fixtureSdk;
        registrations.AddSingleton(maintenance);
        using var services = registrations.BuildServiceProvider();
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
        {
            await db.Database.EnsureCreatedAsync();
            var seed = services.GetRequiredService<ILocalGptRuntimePolicySeedDataService>().GetSeed();
            db.SystemVariables.AddRange(seed.SystemVariables.Select(v => new SystemVariable { Name = v.Name, ValueString = v.Value, DataType = v.DataType }));
            db.RegexPatterns.AddRange(seed.RegexPatterns.Select(v => new RegexPattern { Name = v.Name, Pattern = v.Pattern, Flags = v.Flags }));
            await db.SaveChangesAsync();
            if (!portableScenario)
                await VerifyPlanSeedAsync(db, services.GetRequiredService<ILocalGptRuntimePolicySeedDataService>());
        }
        var policy = services.GetRequiredService<ILocalGptRuntimePolicyDataService>();
        policy.Reload();
        var artifacts = DispatchProxy.Create<ICouncilArtifactService, FixturePorts>();
        var exportRoot = Path.Combine(stage, "exports");
        ((FixturePorts)(object)artifacts).ExportRoot = exportRoot;
        var builder = services.GetRequiredService<IArtifactBuildExecutor>();
        var codegen = new CodeGenerationWorkflowService(factory, artifacts, builder, maintenance, null!, null!,
            services.GetRequiredService<IRegexPatternService>(), policy, services.GetRequiredService<IPlatformRuntimeService>(),
            null!, services.GetRequiredService<IBuildDiagnosticSummaryService>(), NullLogger<CodeGenerationWorkflowService>.Instance);
        var uploads = services.GetRequiredService<ChatUploadWorkspaceService>();
        // The product root is getter-only. Redirect this fixture instance before the first upload.
        typeof(ChatUploadWorkspaceService).GetField("<WorkspaceRoot>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(uploads, Path.Combine(stage, "uploads"));
        if (portableScenario)
        {
            await PortableScenario.RunAsync(stage, uploads, args.Length > 2 ? args[2] : null);
            return;
        }
        var evidence = new List<object>();
        foreach (var broken in new[] { false, true })
        {
            var scenario = broken ? "missing-reference" : "valid";
            var libraryPath = broken ? "../Missing/Core.csproj" : "../Math/Core.csproj";
            var files = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Nuts.slnx"] = """<Solution><Project Path="src/App/App.csproj"/><Project Path="src/Math/Core.csproj"/></Solution>""",
                ["src/Math/Core.csproj"] = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""",
                ["src/Math/Number.cs"] = "namespace FixtureMath; public static class Number { public static int Answer => 42; }",
                ["src/App/App.csproj"] = $"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include="{libraryPath}"/></ItemGroup></Project>""",
                ["src/App/Program.cs"] = "System.Console.WriteLine(FixtureMath.Number.Answer);"
            };
            var review = await codegen.CreateReviewAsync(new()
            {
                Title = $"F07 {scenario}", Goal = "Export and reopen both projects, then verify the approved solution with the registered compiler.",
                ChangeSummary = scenario,
                Files = files.Select(pair => new CodeGenerationFileSpec { RelativePath = pair.Key, Content = pair.Value, Purpose = "Codex testing F07" }).ToList(),
                Outputs = [new CodeGenerationOutputSpec { Name = "Nuts", Kind = CodeGenerationOutputKinds.SourceFiles }]
            });
            var exported = await codegen.ExecuteReviewAsync(review.Id, new()
            {
                ExpectedReviewHash = review.ReviewHash, UserConfirmed = true, DecisionNote = "Codex testing F07 isolated source export"
            });
            Require(exported.Status == CodeGenerationReviewStatuses.Generated && exported.ReviewHash == review.ReviewHash, $"Export failed: {exported.Status}");
            var zipBytes = await File.ReadAllBytesAsync(Path.Combine(exportRoot, exported.ZipFileName));
            var reopened = await uploads.CreateWorkspaceAsync($"Codex testing F07 {scenario}", [new(exported.ZipFileName, "application/zip", zipBytes.Length, zipBytes)]);
            var inventory = uploads.QueryFiles(reopened.WorkspaceName, 1, 0, extension: "absent");
            Require(inventory.Files.Count == 0 && inventory.ArchiveRoots.Count == 1, "The paging control or archive-root count is wrong.");
            var solution = inventory.ProjectFiles.Single(path => path.EndsWith("/Nuts.slnx", StringComparison.Ordinal));
            var descriptors = inventory.ProjectFiles.Select(path => Path.GetRelativePath(Path.GetDirectoryName(solution)!, path).Replace('\\', '/')).Order().ToArray();
            Require(descriptors.SequenceEqual(new[] { "Nuts.slnx", "src/App/App.csproj", "src/Math/Core.csproj" }), "Incomplete project discovery: " + string.Join(", ", descriptors));
            var verifiedRoot = Path.GetFullPath(Path.Combine(reopened.RootPath, Path.GetDirectoryName(solution)!));
            Require(Path.GetRelativePath(Path.Combine(stage, "uploads"), verifiedRoot).Split(Path.DirectorySeparatorChar)[0] != "..", "Source worktree escaped the fixture.");
            var scratch = Path.Combine(stage, "build", scenario);
            // Compilation writes bin/obj. Transfer only the five verified reviewed bytes to a clean test-owned working tree.
            foreach (var file in files)
            {
                var source = Path.Combine(verifiedRoot, file.Key);
                var bytes = await File.ReadAllBytesAsync(source);
                Require(bytes.SequenceEqual(Encoding.UTF8.GetBytes(file.Value)), "Round-trip source mismatch: " + file.Key);
                var target = Path.Combine(scratch, file.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await File.WriteAllBytesAsync(target, bytes);
            }
            var solutionPath = Path.Combine(scratch, Path.GetFileName(solution));
            var unapproved = await builder.BuildAsync(solutionPath, scratch, "Release", null, TimeSpan.FromMinutes(2));
            Require(unapproved.Status == "HumanConfirmationRequired", "Unapproved build was accepted.");
            var run = await builder.BuildAsync(solutionPath, scratch, "Release", null, TimeSpan.FromMinutes(2), userConfirmed: true);
            var diagnostics = run.StandardOutput + Environment.NewLine + run.StandardError;
            await File.WriteAllTextAsync(Path.Combine(stage, scenario + ".log"), diagnostics);
            var appDll = Path.Combine(scratch, "src", "App", "bin", "Release", "net10.0", "App.dll");
            if (broken)
                Require(run.Status == "BuildFailed" && run.ExitCode is not null and not 0 && !File.Exists(appDll) && diagnostics.Contains("CS0103") && diagnostics.Contains("Missing"), $"Missing reference produced {run.Status}, {run.ExitCode}: {diagnostics}");
            else
                Require(run.Succeeded && run.ExitCode == 0 && File.Exists(appDll), $"Valid solution produced {run.Status}, {run.ExitCode}: {diagnostics}");
            evidence.Add(new
            {
                scenario, review.Id, review.ReviewHash, zipSha256 = Convert.ToHexString(SHA256.HashData(zipBytes)), reopened.WorkspaceName,
                inventory.ProjectFiles, verifiedReviewedFiles = files.Count, sdk = version, run.Status, run.ExitCode,
                appSha256 = File.Exists(appDll) ? Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(appDll))) : null
            });
        }
        var json = JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(stage, "evidence.json"), json);
        Console.WriteLine(json);

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }

    private static async Task VerifyPlanSeedAsync(LocalGptMemoryDbContext db, ILocalGptRuntimePolicySeedDataService seeds)
    {
        const string key = "CouncilFileWorkPlanPacketInstruction";
        const string legacy = DatabaseInitializationService.LegacyFileWorkPlanPacket;
        var current = seeds.GetSeed().SystemVariables.Single(v => v.Name == key);
        if (current.Value.Contains(".cs", StringComparison.OrdinalIgnoreCase) ||
            !new[] { "RequiredDotNetTargets", "ExcludeDevExpress", "one standalone file", "draftDependencies", "project file" }
                .All(token => current.Value.Contains(token, StringComparison.Ordinal)))
            throw new InvalidOperationException("The default must cover standalone files and project targets without supplying C# paths.");

        var catalog = DispatchProxy.Create<IInitialDataCatalog, FixturePorts>();
        ((FixturePorts)(object)catalog).Variables = [new InitialVariable(key, current.Value, current.DataType)];
        var initializer = new DatabaseInitializationService(null!, null!, null!, catalog, seeds, null!, null!, null!,
            NullLogger<DatabaseInitializationService>.Instance);
        var seedVariables = typeof(DatabaseInitializationService).GetMethod("SeedVariablesAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<LocalGptMemoryDbContext, CancellationToken, Task>>(initializer);
        var row = await db.SystemVariables.SingleAsync(v => v.Name == key);
        foreach (var value in new[] { legacy + " ", legacy + " Custom policy.", legacy, current.Value })
        {
            row.ValueString = value;
            await db.SaveChangesAsync();
            var before = row.LastUpdated;
            await seedVariables(db, CancellationToken.None);
            await db.SaveChangesAsync();
            await db.Entry(row).ReloadAsync();
            if (row.ValueString != (value == legacy ? current.Value : value) || (value != legacy && before != row.LastUpdated))
                throw new InvalidOperationException("The planning seed must upgrade only the exact old default, once.");
        }
        Console.WriteLine("PASS file planning defaults, exact upgrade, custom instructions and repeat initialization.");
    }
}

public class FixturePorts : DispatchProxy
{
    public IReadOnlyList<InitialVariable>? Variables { get; set; }
    public string? ExportRoot { get; set; }
    public ProjectCompilerInstallation? Sdk { get; set; }
    protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
    {
        "get_ArtifactRoot" => ExportRoot!,
        "get_Variables" => Variables!,
        "GetCompilerInstallationsAsync" => Task.FromResult<IReadOnlyList<ProjectCompilerInstallation>>([Sdk!]),
        "GetWorkspaceRootsAsync" => Task.FromResult<IReadOnlyList<ProjectWorkspaceRoot>>([]),
        _ => throw new NotSupportedException(method?.Name)
    };
}

sealed class FixtureDatabaseInitialization : IDatabaseInitializationService
{
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
