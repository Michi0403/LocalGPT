[CmdletBinding()]
param(
    [string]$HistoricalReport,
    [string]$PublisherAssembly,
    [string]$LocalGptAssembly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = Split-Path -Parent $PSScriptRoot
$scorer = Join-Path $repository 'src/LocalGPT/Services/ProviderBenchmarkAnswerChecks.cs'
$stage = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-nuts-evidence-' + [Guid]::NewGuid().ToString('N'))
$dotnet = (Get-Command dotnet -CommandType Application).Source
try {
    New-Item -ItemType Directory -Path $stage | Out-Null
    Copy-Item -LiteralPath $scorer -Destination $stage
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
'@ | Set-Content -LiteralPath (Join-Path $stage 'EvidenceChecks.csproj') -Encoding UTF8

    @'
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

var checks = new ProviderBenchmarkAnswerChecks();
const BenchmarkAnswerCheck loop = BenchmarkAnswerCheck.CSharpLoopBound;
const BenchmarkAnswerCheck settings = BenchmarkAnswerCheck.StructuredSettings;
const string valid = """{"contextTokens":4096,"outputTokens":256,"parallelModels":1,"reason":"Conservative"}""";

Require(checks.Check(loop, "Off-by-one: replace for (int i = 1; i < 5; i++) with for (int i = 1; i <= 5; i++).") == true,
    "A quoted bug followed by the inclusive repair must pass.");
Require(checks.Check(loop, "for (var j = 1; j &lt; 6; ++j)") == true, "The HTML-encoded exclusive 6 repair must pass.");
Require(checks.Check(loop, "C# for loop sum bug 1 2 3 4 5 inclusive <= 5. Use for (var i = 1; i < 5; i++).") == false,
    "Correct keywords cannot override the proposed wrong loop bound.");
Require(checks.Check(loop, "for (var i = 1; i <= 5; other++)") == false, "The increment must change the loop variable.");
Require(checks.Check(loop, "for (var i = 1; i <= 5; i+ +)") == false, "A split increment token must fail.");
Require(checks.Check(loop, "for (var i = 1; i <= 5; i++) then for (var i = 1; i < 5;") == false,
    "A later incomplete proposed header must fail.");
Require(SumWrongControl() == 10 && SumInclusiveControl() == 15 && SumExclusiveControl() == 15,
    "The independently compiled wrong and corrected control loops must return 10, 15 and 15.");

Require(checks.Check(settings, valid) == true, "Valid settings must pass.");
var fence = new string((char)96, 3);
Require(checks.Check(settings, fence + "json\r\n" + valid + "\r\n" + fence) == true, "A fenced CRLF object must pass.");
Require(checks.Check(settings, valid[..^1]) == false, "Truncated settings must fail.");
Require(checks.Check(settings, valid.Replace("4096", "\"4096\"")) == false, "String token counts must fail.");
Require(checks.Check(settings, valid.Replace("256", "4097")) == false, "Output cannot exceed context.");
Require(checks.Check(settings, valid.Replace("\"parallelModels\":1", "\"parallelModels\":1,\"parallelModels\":1")) == false,
    "Duplicate keys must fail.");
Require(checks.Check(settings, valid.Replace("Conservative", "  ")) == false, "An empty reason must fail.");
Console.WriteLine("PASS: deterministic corrected and wrong loop bounds, compiled C# controls, strict JSON and malformed controls.");

if (args.Length > 0 && args[0] != "-")
{
    var reportPath = Path.GetFullPath(args[0]);
    var evidenceRoot = Directory.GetParent(Path.GetDirectoryName(reportPath)!)!.FullName;
    using var archive = JsonDocument.Parse(File.ReadAllText(reportPath));
    var tasks = archive.RootElement.GetProperty("report").GetProperty("targets").EnumerateArray()
        .SelectMany(target => target.GetProperty("profiles").EnumerateArray())
        .SelectMany(profile => profile.GetProperty("tasks").EnumerateArray())
        .Where(task => task.GetProperty("taskName").GetString() == "C# correctness")
        .ToList();
    var previouslyAccepted = tasks.Where(task => task.GetProperty("succeeded").GetBoolean()).ToList();
    var acceptedNow = 0;
    var rejectedNow = 0;
    foreach (var task in previouslyAccepted)
    {
        var artifactId = task.GetProperty("evidenceArtifactId").GetString()!;
        var segments = artifactId.Split('/');
        Require(segments.Length == 2 && Guid.TryParseExact(segments[0], "N", out _) &&
            segments[1].StartsWith("task-", StringComparison.Ordinal) && Path.GetFileName(segments[1]) == segments[1],
            "Expected a task archive ID relative to the evidence root.");
        using var payload = JsonDocument.Parse(File.ReadAllText(Path.Combine(evidenceRoot, segments[0], segments[1])));
        var result = checks.Check(loop, payload.RootElement.GetProperty("responseText").GetString()!);
        if (result == true)
            acceptedNow++;
        else
            rejectedNow++;
    }
    Require(tasks.Count == 40 && previouslyAccepted.Count == 35 && acceptedNow == 15 && rejectedNow == 20,
        $"Unexpected historical replay totals: {tasks.Count} recorded, {previouslyAccepted.Count} accepted historically, {acceptedNow} pass and {rejectedNow} fail now.");
    Console.WriteLine("PASS: 40 historical C# cases, 35 previously accepted, 15 correct retained and 20 previously accepted wrong answers rejected.");
}

var applicationDirectories = args.Skip(1).Where(argument => argument != "-")
    .Select(argument => Path.GetDirectoryName(Path.GetFullPath(argument))!).Distinct(StringComparer.Ordinal).ToList();
AssemblyLoadContext.Default.Resolving += (context, assemblyName) =>
{
    var path = applicationDirectories.Select(directory => Path.Combine(directory, assemblyName.Name + ".dll"))
        .FirstOrDefault(File.Exists);
    return path is null ? null : context.LoadFromAssemblyPath(path);
};

if (args.Length > 1 && args[1] != "-")
{
    var publisherPath = Path.GetFullPath(args[1]);
    var publisher = AssemblyLoadContext.Default.LoadFromAssemblyPath(publisherPath);
    var serviceType = publisher.GetType("PublisherStudio.Services.PublicationEditorTextService", throwOnError: true)!;
    var service = Activator.CreateInstance(serviceType, CreateLogger(serviceType))!;
    var parse = serviceType.GetMethod("ParsePreferredAiModels")!;
    foreach (var count in new[] { 20, 172 })
    {
        var routes = Enumerable.Range(1, count)
            .Select(number => $"ollama|http://test-{number}.invalid:11434|same-model")
            .ToArray();
        var input = string.Join("\r\n", routes.Concat(new[] { routes[0].ToUpperInvariant(), "", new string('x', 257) }));
        var actual = (List<string>)parse.Invoke(service, new object?[] { input })!;
        Require(actual.SequenceEqual(routes), $"Publisher must preserve all {count} distinct provider-qualified routes in order.");
    }
    Console.WriteLine("PASS: compiled PublisherStudio selection service preserved 20 and 172 ordered provider-qualified routes.");
}

if (args.Length > 2 && args[2] != "-")
{
    var localGpt = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
    var assessmentType = localGpt.GetType("LocalGPT.Services.NutsBenchmarkAssessment", throwOnError: true)!;
    var assessment = Activator.CreateInstance(assessmentType, null, null, CreateLogger(assessmentType))!;
    var assessAnswer = assessmentType.GetMethod("AssessAnswer", BindingFlags.Instance | BindingFlags.NonPublic)!;
    using var expectedDocument = JsonDocument.Parse("true");
    var expected = new Dictionary<string, JsonElement> { ["approved"] = expectedDocument.RootElement };
    var answers = new (string Text, bool FormatValid, bool Correct)[]
    {
        ("""{"approved":true}""", true, true),
        ("```json\n{&quot;approved&quot;:true}\n```", true, true),
        ("""{"approved":false}""", true, false),
        ("""{"approved":"true"}""", true, false),
        ("""{"approved":true""", false, false),
        ("""{"approved":true,"approved":true}""", false, false)
    };
    foreach (var (answer, formatValid, correct) in answers)
    {
        var observed = ((bool FormatValid, bool Correct))assessAnswer.Invoke(assessment, new object[] { answer, expected })!;
        Require(observed == (formatValid, correct), $"Unexpected exact-answer disposition for {answer}: {observed}.");
    }
    Console.WriteLine("PASS: compiled NUTS assessment distinguishes correct, wrong, wrong-type, truncated and duplicate-key answers.");

    var serviceType = localGpt.GetType("LocalGPT.Services.ProviderModelBenchmarkService", throwOnError: true)!;
    var constructor = serviceType.GetConstructors().Single();
    var dependencies = new object?[constructor.GetParameters().Length];
    dependencies[^1] = CreateLogger(serviceType);
    var policyIndex = Array.FindIndex(constructor.GetParameters(), parameter => parameter.Name == "runtimePolicy");
    dependencies[policyIndex] = DispatchProxy.Create(constructor.GetParameters()[policyIndex].ParameterType, typeof(ArchivePolicy));
    // Use the real archive loader with a fixed buffer setting. This fixture creates no provider client.
    var service = constructor.Invoke(dependencies);
    var load = serviceType.GetMethod("LoadStoredEvidenceAsync")!;
    var fixtures = new (string Run, string Task)[]
    {
        ("2dac228352b243c693bcdf1756812293", "task-b0f8e94b2c94578c-d37784e37891-01.json"),
        ("a8e709bb533245339c09ae79ffaefb16", "task-b0f8e94b2c94578c-62f3b4341e25-01.json"),
        ("f77022f5ea094165a5d21bd357746aae", "task-7648ee7265f3ff54-ebdb7e5dc01b-01.json")
    };
    foreach (var (run, taskFile) in fixtures)
    {
        var read = (Task)load.Invoke(service, new object[] { Guid.ParseExact(run, "N"), CancellationToken.None })!;
        await read;
        var report = read.GetType().GetProperty("Result")!.GetValue(read);
        Require(report is not null, $"Missing legacy report {run} in LocalGPT application data.");
        var linked = (System.Collections.IEnumerable)report!.GetType().GetProperty("UnlinkedTasks")!.GetValue(report)!;
        var recovered = linked.Cast<object>().Single();
        var task = recovered.GetType().GetProperty("Task")!.GetValue(recovered)!;
        var type = task.GetType();
        Require((string?)type.GetProperty("EvidenceArtifactId")!.GetValue(task) == $"{run}/{taskFile}",
            $"Recovered artifact identity differs for {run}.");
        Require(type.GetProperty("ResponseCompleted")!.GetValue(task) is null &&
            type.GetProperty("AnswerCorrect")!.GetValue(task) is null && type.GetProperty("Failure")!.GetValue(task) is null,
            $"The legacy artifact for {run} has an inferred terminal outcome.");
        Console.WriteLine($"PASS: restored {run}/{taskFile} with original outcome fields unknown.");
    }
}

object CreateLogger(Type serviceType)
{
    var logger = typeof(NullLogger<>).MakeGenericType(serviceType);
    return logger.GetField("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null)
        ?? logger.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)!.GetValue(null)!;
}

void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

int SumWrongControl()
{
    var sum = 0;
    for (var i = 1; i < 5; i++)
        sum += i;
    return sum;
}

int SumInclusiveControl()
{
    var sum = 0;
    for (var i = 1; i <= 5; i++)
        sum += i;
    return sum;
}

int SumExclusiveControl()
{
    var sum = 0;
    for (var i = 1; i < 6; i++)
        sum += i;
    return sum;
}

public class ArchivePolicy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? arguments)
    {
        if (method?.Name != "GetJson" || arguments?[0] is not "ModelBenchmarkRuntimeParametersJson")
            throw new InvalidOperationException($"Unexpected archive policy call {method?.Name}.");

        var values = Activator.CreateInstance(method.GetGenericArguments().Single())!;
        values.GetType().GetProperty("EvidenceStreamBufferBytes")!.SetValue(values, 4096);
        return values;
    }
}
'@ | Set-Content -LiteralPath (Join-Path $stage 'Program.cs') -Encoding UTF8

    $reportArgument = if ($HistoricalReport) { (Resolve-Path -LiteralPath $HistoricalReport).Path } else { '-' }
    $publisherArgument = if ($PublisherAssembly) { (Resolve-Path -LiteralPath $PublisherAssembly).Path } else { '-' }
    $localGptArgument = if ($LocalGptAssembly) { (Resolve-Path -LiteralPath $LocalGptAssembly).Path } else { '-' }
    & $dotnet run --project (Join-Path $stage 'EvidenceChecks.csproj') -- $reportArgument $publisherArgument $localGptArgument
    if ($LASTEXITCODE -ne 0) {
        throw "NUTS evidence assertions failed with exit code $LASTEXITCODE."
    }
}
finally {
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $target = [IO.Path]::GetFullPath($stage)
    if ($target.StartsWith($temp, [StringComparison]::Ordinal) -and
        ([IO.Path]::GetFileName($target) -match '^localgpt-nuts-evidence-[0-9a-f]{32}$') -and
        (Test-Path -LiteralPath $target -PathType Container)) {
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}
