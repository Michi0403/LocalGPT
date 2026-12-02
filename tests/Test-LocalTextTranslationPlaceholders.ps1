$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = Split-Path -Parent $PSScriptRoot
$stage = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-translation-' + [Guid]::NewGuid().ToString('N'))
$dotnet = (Get-Command dotnet -CommandType Application).Source
try {
    New-Item -ItemType Directory -Path $stage | Out-Null
    $appProject = [Security.SecurityElement]::Escape((Join-Path $repository 'src/LocalGPT/LocalGPT.csproj'))
    $project = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="__LOCALGPT_PROJECT__" />
  </ItemGroup>
</Project>
'@
    $project.Replace('__LOCALGPT_PROJECT__', $appProject) | Set-Content (Join-Path $stage 'TranslationChecks.csproj')
    @'
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Localization;
using LocalGPT.Services.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ConfigurationRoot = LocalGPT.BusinessObjects.ConfigurationRoot;

const string fixture = "The observatory opens at sunrise. Bring a warm jacket.\nBring 12 sample cards for {name}.";
var provider = new TranslationProvider();
using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();
var services = new ServiceCollection();
services.AddLogging();
var catalogRoot = Path.Combine(args[0], "Localization");
Directory.CreateDirectory(catalogRoot);
File.WriteAllText(Path.Combine(catalogRoot, "en-US.json"), """{"Hello":"Hello","Goodbye":"Goodbye"}""");
File.WriteAllText(Path.Combine(catalogRoot, "de-DE.json"), """{"Hello":"Hallo","Goodbye":"Auf Wiedersehen"}""");
File.WriteAllText(Path.Combine(catalogRoot, "it-IT.json"), """{"Hello":"Ciao","Goodbye":"Arrivederci"}""");
File.WriteAllText(Path.Combine(catalogRoot, "pl-PL.json"), """{"Hello":"Cześć"}""");
services.AddSingleton<IWebHostEnvironment>(WebApplication.CreateBuilder(new WebApplicationOptions
{
    ContentRootPath = args[0]
}).Environment);
services.AddSingleton<ILocalGptLocalizationService, LocalGptLocalizationService>();
services.AddDbContextFactory<LocalGptMemoryDbContext>(options => options.UseSqlite(connection));
services.AddSingleton<IDatabaseInitializationService, FixtureDatabaseInitialization>();
services.AddSingleton<ILocalGptRuntimePolicySeedDataService, LocalGptRuntimePolicySeedDataService>();
services.AddSingleton<ILocalGptRuntimePolicyStoreService, LocalGptRuntimePolicyStoreService>();
services.AddSingleton<ILocalGptRuntimePolicyDataService, LocalGptRuntimePolicyDataService>();
services.AddSingleton<IJsonTextService, JsonTextService>();
services.AddSingleton<IRegexEngineService, RegexEngineService>();
services.AddSingleton<IRegexCompilationService, RegexCompilationService>();
services.AddSingleton<IRegexPatternService, RegexPatternService>();
services.AddOptions<ConfigurationRoot>().Configure(options =>
{
    options.AICore = new AICoreOptions
    {
        OllamaCore = new OllamaCoreOptions { Uri = "http://translation.test/" },
        ChatGPTLocalCore = new ChatGPTLocalCoreOptions { Endpoint = "" }
    };
});
services.AddHttpClient("LocalGPTTranslation").ConfigurePrimaryHttpMessageHandler(() => provider);
services.AddTransient<LocalTextTranslationService>();
using var serviceProvider = services.BuildServiceProvider();
var factory = serviceProvider.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
await using var db = factory.CreateDbContext();
await db.Database.EnsureCreatedAsync();
var seed = serviceProvider.GetRequiredService<ILocalGptRuntimePolicySeedDataService>().GetSeed();
db.SystemVariables.AddRange(seed.SystemVariables.Select(row => new SystemVariable
{
    Name = row.Name, ValueString = row.Value, DataType = row.DataType
}));
db.RegexPatterns.AddRange(seed.RegexPatterns.Select(row => new RegexPattern
{
    Name = row.Name, Pattern = row.Pattern, Flags = row.Flags
}));
await db.SaveChangesAsync();
var runtimePolicy = serviceProvider.GetRequiredService<ILocalGptRuntimePolicyDataService>();
runtimePolicy.Reload();
var service = serviceProvider.GetRequiredService<LocalTextTranslationService>();
var cultures = serviceProvider.GetRequiredService<ILocalGptLocalizationService>().GetCompleteCultures();
Require(cultures.Contains("it-IT") && !cultures.Contains("pl-PL"), "Include complete catalogs and reject incomplete catalogs without English fallback.");

var result = await service.TranslateAsync(fixture, "en", "de", default);
Require(result.Text == "Das Observatorium öffnet bei Sonnenaufgang.\nBringen Sie 12 Karten für {name} mit.", "Preserve the exact placeholder with the number and line break.");
Require(result.ModelName == "translategemma:fallback" && provider.Requests == 2, "Retry another route after its predecessor drops a placeholder.");
Require(provider.Prompt.Contains("{LGPTTOKEN0}", StringComparison.Ordinal) &&
    !provider.Prompt.Contains("{name}", StringComparison.Ordinal), "Mask the original placeholder in the provider request.");

provider.Answer = "{LGPTTOKEN2}, {LGPTTOKEN0}, {LGPTTOKEN1}, {LGPTTOKEN3}";
result = await service.TranslateAsync("{name}, {Name}, {{name}}, {name}", "en", "de", default);
Require(result.Text == "{{name}}, {name}, {Name}, {name}", "Restore reordered, repeated, and case-distinct placeholders.");

provider.Answer = "{LGPTTOKEN0}, {LGPTTOKEN0}";
try
{
    await service.TranslateAsync("Bring {name} and {count}.", "en", "de", default);
    throw new Exception("A duplicated token must never pass review as a complete translation.");
}
catch (InvalidOperationException failure) when (failure.Message.Contains("preserved the placeholders", StringComparison.Ordinal))
{
}

provider.Answer = "Hallo!";
result = await service.TranslateAsync("Hello!", "en", "de", default);
Require(result.Text == "Hallo!" && !provider.Prompt.Contains("Copy every placeholder", StringComparison.Ordinal),
    "Keep the normal request and response path for ordinary text.");

var selection = await db.SystemVariables.SingleAsync(row => row.Name == "TranslationPlaceholderRegexName");
var originalRule = seed.RegexPatterns.Single(row => row.Name == selection.ValueString);
var patterns = serviceProvider.GetRequiredService<IRegexPatternService>();
const string customName = "test.translation.placeholder";
await patterns.AddOrUpdateAsync(new(customName, originalRule.Pattern + @"|<<[a-z]+>>", originalRule.Flags));
selection.ValueString = customName;
await db.SaveChangesAsync();
runtimePolicy.Reload();
provider.Answer = "Hallo {LGPTTOKEN0}!";
result = await service.TranslateAsync("Hello <<name>>!", "en", "de", default);
Require(result.Text == "Hallo <<name>>!" && !provider.Prompt.Contains("<<name>>", StringComparison.Ordinal),
    "Use the custom regex selected by the persisted system variable.");

await patterns.AddOrUpdateAsync(new(customName, originalRule.Pattern + @"|\[\[[a-z]+\]\]", originalRule.Flags));
result = await service.TranslateAsync("Hello [[name]]!", "en", "de", default);
Require(result.Text == "Hallo [[name]]!" && !provider.Prompt.Contains("[[name]]", StringComparison.Ordinal),
    "Use updates to the stored regex on the same translation service instance.");

selection.ValueString = "test.translation.missing";
await db.SaveChangesAsync();
runtimePolicy.Reload();
var requestsBeforeMissingRule = provider.TotalRequests;
try
{
    await service.TranslateAsync("Hello {name}!", "en", "de", default);
    throw new Exception("A missing configured rule must stop translation.");
}
catch (KeyNotFoundException failure) when (failure.Message.Contains(selection.ValueString, StringComparison.Ordinal))
{
}
Require(provider.TotalRequests == requestsBeforeMissingRule, "Stop before contacting the provider when the configured regex is missing.");

Console.WriteLine("Passed SQLite-backed regex selection and updates, exact placeholder round trips, fallback and duplicate rejection.");

static void Require(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
}

sealed class TranslationProvider : HttpMessageHandler
{
    public int Requests { get; private set; }
    public int TotalRequests { get; private set; }
    public string Prompt { get; private set; } = "";
    public string? Answer { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        TotalRequests++;
        if (request.Method == HttpMethod.Get)
            return Reply(new { models = new[] { new { name = "translategemma:first" }, new { name = "translategemma:fallback" } } });

        Requests++;
        var payload = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
        Prompt = payload.GetProperty("messages")[0].GetProperty("content").GetString()!;
        var content = Answer ?? (Requests == 1
            ? "Bringen Sie 12 Karten mit."
            : "Das Observatorium öffnet bei Sonnenaufgang.\nBringen Sie 12 Karten für {lgpttoken0} mit.");
        return Reply(new { done_reason = "stop", message = new { content } });
    }

    private static HttpResponseMessage Reply(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
}

sealed class FixtureDatabaseInitialization : IDatabaseInitializationService
{
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
'@ | Set-Content -Encoding UTF8 (Join-Path $stage 'Program.cs')

    & $dotnet run --project (Join-Path $stage 'TranslationChecks.csproj') -p:BuildLocalGptDocumentation=false -p:NuGetAudit=false -- $stage
    if ($LASTEXITCODE -ne 0) { throw "Translation regression check exited with code $LASTEXITCODE." }
}
finally {
    if (Test-Path -LiteralPath $stage) {
        $resolvedStage = Get-Item -LiteralPath $stage
        if ($resolvedStage.FullName -ne [IO.Path]::GetFullPath($stage) -or
            ($resolvedStage.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Cannot clean up an unexpected test directory.'
        }
        Remove-Item -LiteralPath $resolvedStage.FullName -Recurse -Force
    }
}
