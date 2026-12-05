[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $InstalledAssembly,
    [Parameter(Mandatory)][string] $Output,
    [string] $Origin = 'http://127.0.0.1:5000'
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($Output)
$assembly = (Resolve-Path -LiteralPath $InstalledAssembly).Path
$stage = Join-Path $root 'validator'
New-Item -ItemType Directory -Force -Path $stage | Out-Null
$catalog = Join-Path $root 'dx-descriptors.json'
Invoke-WebRequest -UseBasicParsing -Uri "$Origin/api/dxai/functions" -OutFile $catalog
$project = Join-Path $stage 'Validator.csproj'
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
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;

var installedAssembly = Path.GetFullPath(args[0]);
var assemblyDirectory = Path.GetDirectoryName(installedAssembly)!;
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var sibling = Path.Combine(assemblyDirectory, name.Name + ".dll");
    return File.Exists(sibling) ? context.LoadFromAssemblyPath(sibling) : null;
};
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(installedAssembly);
var registryType = assembly.GetType("LocalGPT.Services.DxAiFunctionRegistry", throwOnError: true)!;
// Exercise only the pure parameter validator. No host starts and no registry invocation is available.
var registry = RuntimeHelpers.GetUninitializedObject(registryType);
var validate = registryType.GetMethod("ValidateSchemaElement", BindingFlags.Instance | BindingFlags.NonPublic)
    ?? throw new InvalidOperationException("Installed schema validator was not found.");
using var input = JsonDocument.Parse(File.ReadAllText(args[1]));
var results = new List<object>();
var fixtures = new List<object>();
var schemaFailures = 0;
foreach (var descriptor in input.RootElement.EnumerateArray())
{
    var name = descriptor.GetProperty("name").GetString()!;
    using var schemaDocument = JsonDocument.Parse(descriptor.GetProperty("parameterSchemaJson").GetString()!);
    var schema = schemaDocument.RootElement;
    var request = Sample(schema, "arguments");
    var valid = Check(schema, request);
    var required = Required(schema).ToArray();
    var invalid = 0;
    var testedTypes = 0;
    var wrongTypesRejected = 0;
    foreach (var field in required)
    {
        var mutated = (JsonObject)request!.DeepClone();
        mutated.Remove(field);
        if (!Check(schema, mutated))
            invalid++;
        var fieldSchema = schema.GetProperty("properties").GetProperty(field);
        if (fieldSchema.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String)
        {
            testedTypes++;
            mutated[field] = type.GetString() == "array" ? new JsonObject() : new JsonArray();
            if (!Check(schema, mutated))
                wrongTypesRejected++;
        }
    }
    var scalarRootRejected = !Check(schema, JsonValue.Create("wrong root type"));
    var arrayRootRejected = !Check(schema, new JsonArray());
    var wrongRootRejected = scalarRootRejected && arrayRootRejected;
    var passed = valid && wrongRootRejected && invalid == required.Length && wrongTypesRejected == testedTypes;
    schemaFailures += passed ? 0 : 1;
    var visible = descriptor.GetProperty("availableToAi").GetBoolean();
    var requiresConfirmation = descriptor.GetProperty("requiresHumanConfirmation").GetBoolean();
    results.Add(new { name, visible, requiresConfirmation, valid, wrongRootRejected,
        scalarRootRejected, arrayRootRejected, requiredMissingRejected = invalid, requiredCount = required.Length,
        wrongTypesRejected, testedTypes, passed });
    fixtures.Add(new { functionName = name, arguments = request, visible, requiresConfirmation,
        schema = schema.Clone(), purpose = descriptor.GetProperty("purpose") });
}
var options = new JsonSerializerOptions { WriteIndented = true };
File.WriteAllText(Path.Combine(args[2], "dx-schema-validation.json"), JsonSerializer.Serialize(results, options));
File.WriteAllText(Path.Combine(args[2], "dx-schema-fixtures.json"), JsonSerializer.Serialize(fixtures, options));
Console.WriteLine($"Installed schema validator: {results.Count - schemaFailures}/{results.Count} passed; 0 handlers dispatched.");
return schemaFailures == 0 ? 0 : 1;

bool Check(JsonElement schema, JsonNode? candidate)
{
    var parameters = JsonSerializer.SerializeToElement(candidate);
    return (string)validate.Invoke(registry, [schema, parameters, "arguments"])! == "";
}

static IEnumerable<string> Required(JsonElement schema) =>
    schema.TryGetProperty("required", out var fields)
    ? fields.EnumerateArray().Select(field => field.GetString()!)
    : [];

static int Bound(JsonElement schema, string name, int fallback) =>
    schema.TryGetProperty(name, out var bound) && bound.TryGetInt32(out var value) ? value : fallback;

static JsonNode? Sample(JsonElement schema, string field)
{
    if (schema.TryGetProperty("enum", out var choices) && choices.GetArrayLength() > 0)
        return JsonNode.Parse(choices[0].GetRawText());

    var type = schema.TryGetProperty("type", out var kind) ? kind.GetString() : null;
    switch (type)
    {
        case "object":
            var obj = new JsonObject();
            foreach (var property in Required(schema))
                obj.Add(property, Sample(schema.GetProperty("properties").GetProperty(property), property));
            for (var index = obj.Count; index < Bound(schema, "minProperties", 0); index++)
                obj.Add($"qaField{index}", "qa");
            return obj;
        case "array":
            var array = new JsonArray();
            for (var index = 0; index < Bound(schema, "minItems", 0); index++)
                array.Add(schema.TryGetProperty("items", out var item) ? Sample(item, field) : JsonValue.Create("qa"));
            return array;
        case "string":
            if (schema.TryGetProperty("format", out var format) && format.GetString() == "uuid")
                return JsonValue.Create("01234567-89ab-4cde-8123-456789abcdef");
            var min = Bound(schema, "minLength", 0);
            var max = Bound(schema, "maxLength", int.MaxValue);
            var text = "qa-" + field;
            text = text.PadRight(min, 'x');
            return JsonValue.Create(text[..Math.Min(text.Length, max)]);
        case "integer":
        case "number":
            return JsonValue.Create(Math.Clamp(7, Bound(schema, "minimum", int.MinValue),
                Bound(schema, "maximum", int.MaxValue)));
        case "boolean":
            return JsonValue.Create(true);
        default:
            return null;
    }
}
'@ | Set-Content -LiteralPath (Join-Path $stage 'Program.cs') -Encoding utf8

dotnet run --project $project -- $assembly $catalog $root
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
