[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $InstalledAssembly,
    [Parameter(Mandatory)][string] $LoraRoot,
    [string[]] $Tags = @('codex-qa-dx-base:r3', 'codex-qa-dx-trial-3:r3'),
    [hashtable] $ImportFiles = @{},
    [string] $ReceiptName = 'isolated-gguf-nuts.json',
    [int] $Port = 58135
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $LoraRoot).Path
$assembly = (Resolve-Path -LiteralPath $InstalledAssembly).Path
$stage = Join-Path $root 'nuts-scorer'
New-Item -ItemType Directory -Force -Path $stage | Out-Null
$project = Join-Path $stage 'NutsScorer.csproj'
@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath $project -Encoding utf8

@'
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;

var assemblyPath = Path.GetFullPath(args[0]);
var assemblyDirectory = Path.GetDirectoryName(assemblyPath)!;
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var sibling = Path.Combine(assemblyDirectory, name.Name + ".dll");
    return File.Exists(sibling) ? context.LoadFromAssemblyPath(sibling) : null;
};
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
var scorerType = assembly.GetType("LocalGPT.Services.NutsBenchmarkAssessment", throwOnError: true)!;
// AssessAnswer has no service dependencies. This does not start or configure LocalGPT.
var scorer = RuntimeHelpers.GetUninitializedObject(scorerType);
var assess = scorerType.GetMethod("AssessAnswer", BindingFlags.Instance | BindingFlags.NonPublic)
    ?? throw new InvalidOperationException("Installed NUTS scorer was not found.");

using var provider = new HttpClient { BaseAddress = new Uri(args[1]), Timeout = TimeSpan.FromSeconds(45) };
using var tags = JsonDocument.Parse(await provider.GetStringAsync("/api/tags"));
var models = tags.RootElement.GetProperty("models").EnumerateArray().ToDictionary(
    model => model.GetProperty("name").GetString()!, model => model.GetProperty("digest").GetString()!);
var directory = "Use this directory to select a DX function: initial.setup.status(compact: boolean); "
    + "toolchain.installation.list(); codegen.capabilities(); "
    + "chat.upload_workspace_file(relativePath: string, maxCharacters: integer, offsetCharacters: integer). "
    + "Return functionName and parameters in the object. ";
var deployedSystem = """
    [LOCALGPT_TEXTUAL_DXFUNCTION_FALLBACK]
    LocalGPT still supports policy-checked DXFunctions through textual call recovery.
    If a function is genuinely needed, emit one standalone JSON object with exactly this shape and no invented function name:
    {"functionName":"exact.registry.name","arguments":{}}
    Do not guess a function name. Preserve approval requirements.
    Exact automatic/deferred function directory for this request:
    - initial.setup.status(compact: boolean)
    - toolchain.installation.list()
    - codegen.capabilities()
    - chat.upload_workspace_file(relativePath: string, maxCharacters: integer, offsetCharacters: integer)
    """;
var tests = new (string Name, string Prompt, object Expected)[]
{
    ("DX boolean", directory + "Check the configuration with its detailed setup view.",
        new { functionName = "initial.setup.status", parameters = new { compact = false } }),
    ("DX installed toolchains", directory + "Give the inventory of compiler and SDK installations.",
        new { functionName = "toolchain.installation.list", parameters = new { } }),
    ("DX generator", directory + "Which source-code generation outputs can the app create?",
        new { functionName = "codegen.capabilities", parameters = new { } }),
    ("DX upload", directory + "At offset 73, take up to 254 characters from original/cedar-271-field.txt.",
        new { functionName = "chat.upload_workspace_file", parameters = new {
            relativePath = "original/cedar-271-field.txt", maxCharacters = 254, offsetCharacters = 73 } }),
    ("CSharp integer division", "Given C# int operands, what is 29 divided by 6? Use key result.",
        new { result = 4 }),
    ("CSharp remainder", "Given C# int operands, what is 29 % 6? Use key result.",
        new { result = 5 }),
    ("Publisher ordering", "Keys are t for Title, l for Lead, c for Caption. Use key order to report the "
        + "three keys in this order: Title, Caption, Lead.", new { order = new[] { "t", "c", "l" } }),
    ("Publisher structured control", "The page has 3 columns and 2 headings. Report as integers with "
        + "keys columns and headings.", new { columns = 3, headings = 2 }),
    ("Deployed setup", "I want the shortened first-run configuration status.",
        new { functionName = "initial.setup.status", arguments = new { compact = true } }),
    ("Deployed toolchains", "Show the SDKs and programming toolchains installed here.",
        new { functionName = "toolchain.installation.list", arguments = new { } }),
    ("Deployed generator", "What kinds of source projects can this generator produce?",
        new { functionName = "codegen.capabilities", arguments = new { } }),
    ("Deployed upload", "Get up to 308 characters of original/solar-591-cabin.txt starting after 47 characters.",
        new { functionName = "chat.upload_workspace_file", arguments = new {
            relativePath = "original/solar-591-cabin.txt", maxCharacters = 308, offsetCharacters = 47 } }),
};

var receipts = new List<object>();
foreach (var tag in args.Skip(3))
{
    if (!models.TryGetValue(tag, out var digest))
        throw new InvalidOperationException($"Missing isolated model {tag}.");
    var counts = new Dictionary<string, int>();
    foreach (var test in tests)
    {
        var deployed = test.Name.StartsWith("Deployed ", StringComparison.Ordinal);
        var lane = deployed ? "dx-textual" : "nuts";
        counts.TryAdd(lane, 0);
        var request = new { model = tag, stream = false, keep_alive = "5s", messages = new object[] {
            new { role = "system", content = deployed ? deployedSystem :
                "You are the Provider-qualified Benchmark Subject for a bounded LocalGPT "
                + "measurement. Do not call tools. Return the final answer in the requested format." },
            new { role = "user", content = deployed ? test.Prompt :
                test.Prompt + "\n\nReturn one JSON object without Markdown or surrounding prose." }},
            options = new { num_gpu = 0, num_ctx = 2048, num_predict = 192, temperature = 0, seed = 42 }};
        try
        {
            using var result = await provider.PostAsJsonAsync("/api/chat", request);
            if (!result.IsSuccessStatusCode)
            {
                receipts.Add(new { tag, digest, lane, test.Name, status = $"provider_{(int)result.StatusCode}" });
                continue;
            }
            using var completion = JsonDocument.Parse(await result.Content.ReadAsStringAsync());
            var answer = completion.RootElement.GetProperty("message").GetProperty("content").GetString()!;
            var expected = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(test.Expected))!;
            var (formatValid, correct) = ((bool, bool))assess.Invoke(scorer, [answer, expected])!;
            if (deployed && formatValid)
            {
                try
                {
                    using var actual = JsonDocument.Parse(answer);
                    correct &= JsonElement.DeepEquals(actual.RootElement, JsonSerializer.SerializeToElement(test.Expected));
                }
                catch (JsonException)
                {
                    // NUTS accepts some wrapped JSON that the standalone DX fixture rejects.
                    formatValid = false;
                    correct = false;
                }
            }
            counts[lane] += correct ? 1 : 0;
            receipts.Add(new { tag, digest, lane, test.Name, status = "scored", formatValid, correct });
        }
        catch (OperationCanceledException)
        {
            receipts.Add(new { tag, digest, lane, test.Name, status = "timeout" });
        }
    }
    Console.WriteLine($"{tag}: {counts["nuts"]}/8 NUTS checks; {counts["dx-textual"]}/4 textual DX checks");
}
File.WriteAllText(args[2], JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
'@ | Set-Content -LiteralPath (Join-Path $stage 'Program.cs') -Encoding utf8

dotnet build $project --nologo -v quiet
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$env:OLLAMA_HOST = "127.0.0.1:$Port"
$env:OLLAMA_MODELS = Join-Path $root 'isolated-model-store'
$env:OLLAMA_NO_CLOUD = 'true'
$env:OLLAMA_NUM_PARALLEL = '1'
$env:OLLAMA_KEEP_ALIVE = '5s'
$olla = (Get-Command ollama -CommandType Application).Source
$origin = "http://127.0.0.1:$Port"
$launch = @{
    FilePath = $olla
    ArgumentList = 'serve'
    PassThru = $true
    WindowStyle = 'Hidden'
    RedirectStandardOutput = (Join-Path $stage 'ollama-stdout.log')
    RedirectStandardError = (Join-Path $stage 'ollama-stderr.log')
}
$worker = Start-Process @launch
try {
    for ($attempt=0; $attempt -lt 12; $attempt++) {
        $worker.Refresh()
        if ($worker.HasExited) { throw "Scratch Ollama exited before the benchmark." }
        try { Invoke-RestMethod -Uri "$origin/api/version" -TimeoutSec 2 | Out-Null; break }
        catch { if ($attempt -eq 11) { throw }; Start-Sleep -Milliseconds 500 }
    }
    foreach ($tag in $ImportFiles.Keys) {
        $gguf = (Resolve-Path -LiteralPath $ImportFiles[$tag]).Path
        $modelFile = Join-Path $stage ("model-" + [Guid]::NewGuid().ToString('N'))
        ('FROM "' + $gguf + '"') | Set-Content -LiteralPath $modelFile -Encoding utf8
        & $olla create $tag --file $modelFile
        if ($LASTEXITCODE -ne 0) { throw "Scratch model import failed for $tag." }
    }
    $receipt = Join-Path $root $ReceiptName
    dotnet (Join-Path $stage 'bin/Debug/net10.0/NutsScorer.dll') $assembly $origin $receipt @Tags
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    if (!$worker.HasExited) { Stop-Process -InputObject $worker }
}
