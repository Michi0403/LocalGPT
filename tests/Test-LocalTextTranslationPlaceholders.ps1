$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = Split-Path -Parent $PSScriptRoot
$stage = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-translation-' + [Guid]::NewGuid().ToString('N'))
$dotnet = (Get-Command dotnet -CommandType Application).Source
try {
    New-Item -ItemType Directory -Path $stage | Out-Null
    Copy-Item (Join-Path $repository 'src/LocalGPT/Services/LocalTextTranslationService.cs') -Destination $stage
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>
</Project>
'@ | Set-Content (Join-Path $stage 'TranslationChecks.csproj')
    @'
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

const string fixture = "The observatory opens at sunrise. Bring a warm jacket.\nBring 12 sample cards for {name}.";
var provider = new TranslationProvider();
var services = new ServiceCollection();
services.AddOptions<ConfigurationRoot>().Configure(options => options.AICore.OllamaCore.Uri = "http://translation.test/");
services.AddHttpClient(LocalTextTranslationService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => provider);
using var serviceProvider = services.BuildServiceProvider();
var service = new LocalTextTranslationService(
    serviceProvider.GetRequiredService<IHttpClientFactory>(),
    serviceProvider.GetRequiredService<IOptionsMonitor<ConfigurationRoot>>());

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

Console.WriteLine("Passed translation placeholder round trip, missing-token fallback, duplicate rejection and ordinary translation.");

static void Require(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
}

sealed class TranslationProvider : HttpMessageHandler
{
    public int Requests { get; private set; }
    public string Prompt { get; private set; } = "";
    public string? Answer { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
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

namespace LocalGPT.BusinessObjects
{
    public sealed class ConfigurationRoot { public AICoreOptions AICore { get; } = new(); }
    public sealed class AICoreOptions
    {
        public OllamaCoreOptions OllamaCore { get; } = new();
        public OllamaCoreOptions[]? OllamaCores { get; }
        public ChatGPTLocalCoreOptions ChatGPTLocalCore { get; } = new();
        public ChatGPTLocalCoreOptions[]? ChatGPTLocalCores { get; }
    }
    public sealed class OllamaCoreOptions
    {
        public string Uri { get; set; } = "";
        public string ModelName { get; } = "";
    }
    public sealed class ChatGPTLocalCoreOptions
    {
        public string Endpoint { get; } = "";
        public string ApiKey { get; } = "";
        public string ModelName { get; } = "";
    }
}

namespace LocalGPT.Services
{
    public sealed class ProviderModelIdentity
    {
        public string NormalizeEndpoint(string endpoint) => endpoint;
        public string NormalizeOpenAiCompatibleEndpoint(string endpoint) => endpoint;
    }
}
'@ | Set-Content (Join-Path $stage 'Program.cs')

    & $dotnet run --project (Join-Path $stage 'TranslationChecks.csproj') -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw "Translation regression check exited with code $LASTEXITCODE." }
}
finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
