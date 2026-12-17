using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using Microsoft.Extensions.Logging.Abstractions;

// Read-only qualification of schema 4 direct Ollama runs. Keep responses, prompts and endpoints out of output.
internal sealed class DirectEvidenceReplay(TextWriter output)
{
    private readonly JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, Converters = { new JsonStringEnumConverter() }
    };

    public void CheckStockRevision(string original, string revised, string ledgerPath)
    {
        var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        var ledger = Read<StockLedger>(ledgerPath);
        if (string.IsNullOrEmpty(ledger.ScenarioSha256)) throw new InvalidDataException("Missing original scenario digest.");
        var source = Read<NutsBenchmarkScenario>(original, ledger.ScenarioSha256);
        var variant = Read<NutsBenchmarkScenario>(revised);
        ProviderModelBenchmarkReport Check(NutsBenchmarkScenario scenario)
        {
            var report = new ProviderModelBenchmarkReport();
            assessment.Freeze(scenario, report);
            var diagnostic = new StockLedgerReplay(ledger, scenario);
            for (var i = 0; i < scenario.Cases.Count; i++)
                diagnostic.Record(i, JsonSerializer.SerializeToElement(scenario.Cases[i].Expected), true);
            return report;
        }
        var before = Check(source);
        var after = Check(variant);
        var first = JsonSerializer.SerializeToNode(source, options)!;
        var second = JsonSerializer.SerializeToNode(variant, options)!;
        second["revision"] = first["revision"]!.DeepClone();
        second["cases"]![0]!["prompt"] = first["cases"]![0]!["prompt"]!.DeepClone();
        if (source.ScenarioId is null || variant.Revision != source.Revision + 1 || !JsonNode.DeepEquals(first, second)
            || before.NutsCalibrationCases![0].PromptSha256 == after.NutsCalibrationCases![0].PromptSha256)
            throw new InvalidDataException("The calibration control must change only the revision and the first prompt.");
        output.WriteLine($"Stock calibration {before.NutsScenarioIdentity!.Sha256} -> {after.NutsScenarioIdentity!.Sha256}. No dispatch.");
    }

    public void Verify(string directory, string scenarioFile, string? planSha256 = null, string? stockLedgerFile = null,
        Action<DirectContinuation>? continuation = null, PublicCouncilResults? publication = null, string? balanceLedgerSha256 = null,
        DirectDifficultyPreview? preview = null)
    {
        if (continuation != null && string.IsNullOrEmpty(planSha256))
            throw new InvalidDataException("A recovery snapshot requires an independently pinned plan.");
        var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        if (balanceLedgerSha256 is not null && (stockLedgerFile is null || continuation is not null || publication is not null))
            throw new InvalidDataException("Balance review requires an isolated, pinned calibration ledger.");
        var ledger = stockLedgerFile is null ? null : Read<StockLedger>(stockLedgerFile, balanceLedgerSha256);
        if (ledger is not null && (string.IsNullOrEmpty(ledger.ScenarioSha256) || string.IsNullOrEmpty(planSha256)))
            throw new InvalidDataException("A stock diagnostic needs both the plan and scenario digests.");
        var scenario = Read<NutsBenchmarkScenario>(scenarioFile, ledger?.ScenarioSha256);
        if (preview != null && (string.IsNullOrEmpty(planSha256) || scenario.HeldOut))
            throw new InvalidDataException("A difficulty preview requires a pinned practice assessment.");
        var review = new DirectCalibrationReview(assessment, new AcornWorkbookPolicy()).Review(
            directory, scenario, planSha256, output, CancellationToken.None, ledger, balanceLedgerSha256 != null,
            requireOllama: true, observe: preview is null ? null : preview.Observe,
            publication: publication is null ? null : publication.Record);
        preview?.Write(assessment, scenario, output);
        continuation?.Invoke(review.Continuation);
    }

    private T Read<T>(string path, string? expectedSha256 = null)
    {
        if (new FileInfo(path).LinkTarget != null)
            throw new InvalidDataException("Expected a regular evidence file.");
        using var stream = File.OpenRead(path);
        if (expectedSha256 is not null)
        {
            // A self-consistent subset of a run could otherwise pass if its plan and terminal report both changed.
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(stream)), expectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(typeof(T) == typeof(NutsBenchmarkScenario)
                    ? "The scenario differs from the pinned SHA-256." : typeof(T) == typeof(StockLedger)
                        ? "The stock ledger differs from the pinned SHA-256." : "The saved benchmark plan differs from the pinned SHA-256.");
            stream.Position = 0;
        }
        return JsonSerializer.Deserialize<T>(stream, options) ?? throw new InvalidDataException("Empty evidence file.");
    }
}
