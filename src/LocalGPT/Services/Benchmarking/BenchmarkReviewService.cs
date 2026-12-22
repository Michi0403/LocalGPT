using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Reads local plan and receipt files. A review has no dispatch, reservation or training authority.</summary>
internal sealed partial class BenchmarkReviewService(ILogger<BenchmarkReviewService> diagnosticLogger,
    NutsBenchmarkAssessment assessment, AcornWorkbookPolicy policy, ILocalGptApplicationPathService paths)
{
    internal sealed record ReviewResult(CalibrationReview Summary, string Details, bool KnownWorkbook, bool IndependentlyPinned);

    internal async Task<StockFamilyPreparation.Preparation> PreparePrivateAsync(Stream input, long size,
        string digest, CancellationToken token)
    {
        try
        {
            if (size is < 1 or > StockFamilyPreparation.MaximumBytes || digest.Length != 64 || !digest.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("Invalid reference size or SHA-256.");
            var bytes = new byte[size];
            try
            {
                await input.ReadExactlyAsync(bytes, token);
                if (await input.ReadAsync(new byte[1], token) != 0)
                    throw new InvalidDataException("Reference size changed.");
                return await Task.Run(() => new StockFamilyPreparation(diagnosticLogger).PreparePinned(bytes, digest, token), token);
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkReviewService.PreparePrivateAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal NutsBenchmarkScenario FilterComparison()
    {
        try
        {
            const string question = "An EF Core 10 query uses the named filters Tenant and SoftDelete. Include deleted notes for the current tenant only, for one query. " +
                "Reply as JSON with three string fields: method (the LINQ method name only), disable (the filter name), keep (the remaining filter name).";
            const string passage = "EF Core 10 supports named query filters. A query can pass a list of filter names to IgnoreQueryFilters to disable only the listed filters. ";
            NutsBenchmarkCase Case(string name, string context) => new()
            {
                Name = name, TeamKey = "program-compiler-team", Role = "Program architect", Family = "ef10-filter-practice",
                Prompt = context + question,
                Expected = new()
                {
                    ["method"] = JsonSerializer.SerializeToElement("IgnoreQueryFilters"),
                    ["disable"] = JsonSerializer.SerializeToElement("SoftDelete"),
                    ["keep"] = JsonSerializer.SerializeToElement("Tenant")
                }
            };
            var scenario = new NutsBenchmarkScenario
            {
                ScenarioId = new Guid("8ecee908-b5e2-48a4-9485-7d82c609ade7"), Revision = 1,
                Name = "EF Core 10 · named filters with and without a reference",
                Cases = [Case("Question alone", ""), Case("With a short reference", passage)]
            };
            assessment.ValidateDefinition(scenario);
            return scenario;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkReviewService.FilterComparison failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal sealed record PracticeBalance(int Submitted, long Reviewed, int Changed);

    internal PracticeBalance CheckBalance(int proposed)
    {
        try
        {
            var ledger = new BenchmarkResources(diagnosticLogger).Ledger();
            var proposal = JsonSerializer.SerializeToElement(new
            {
                sheetName = "Seed inventory",
                rows = new object[] { new[] { "Variety", "Available" }, new object[] { "Aster", proposed },
                    new object[] { "Poppy", 14 }, new object[] { "Total", new { sum = "B2:B3" } } }
            });
            var result = new StockBalanceReplay(diagnosticLogger, ledger, policy).Record(1, 0, proposal);
            if (!result.Matched || result.Refused)
                throw new InvalidDataException("The independent reference did not verify this proposal.");
            var item = ledger.Cases[0].Items[0];
            return new(proposed, (long)item.Opening + item.Received - item.Issued, result.Cells);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkReviewService.CheckBalance failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal NutsBenchmarkScenario Workbook(int revision)
    {
        try
        {
            return assessment.Parse(
        new BenchmarkResources(diagnosticLogger).Text(revision switch
        {
            1 => "StockV1",
            2 => "StockV2",
            _ => throw new ArgumentOutOfRangeException(nameof(revision))
        }));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkReviewService.Workbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<ReviewResult> ReviewAsync(Guid runId, NutsBenchmarkScenario scenario, string? expectedPlan,
        CancellationToken token, Action<ProviderBenchmarkPlannedProfile, NutsBenchmarkCase, int, ProviderModelBenchmarkTaskEvidenceArchive>? publication = null)
    {
        try
        {
            if (runId == Guid.Empty) throw new ArgumentException("Choose a saved run.");
            var pin = expectedPlan?.Trim();
            if (!string.IsNullOrEmpty(pin) && (pin.Length != 64 || !pin.All(char.IsAsciiHexDigit)))
                throw new ArgumentException("Use a SHA-256 digest with 64 hexadecimal digits.");
            var frozen = new ProviderModelBenchmarkReport();
            var copy = assessment.Freeze(scenario, frozen);
            var root = paths.GetLayout().UserDataRoot;
            return Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var folder = new DirectoryInfo(Path.Combine(root, "BenchmarkEvidence", runId.ToString("N")));
                var plan = new FileInfo(Path.Combine(folder.FullName, "plan.json"));
                foreach (var item in new FileSystemInfo[] { new DirectoryInfo(root), folder.Parent!, folder, plan })
                    if (!item.Exists || item.LinkTarget != null || item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        throw new InvalidDataException("A local plan is required.");
                string digest;
                using (var stream = plan.OpenRead())
                    digest = Convert.ToHexStringLower(SHA256.HashData(stream));
                if (!string.IsNullOrEmpty(pin) && !string.Equals(pin, digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The selected plan differs from the original.");
                StockLedger? ledger = null;
                if (copy.Revision is 1 or 2 && !copy.HeldOut)
                {
                    var known = new ProviderModelBenchmarkReport();
                    assessment.Freeze(Workbook(copy.Revision.Value), known);
                    if (known.NutsScenarioIdentity == frozen.NutsScenarioIdentity)
                        ledger = new BenchmarkResources(diagnosticLogger).Ledger();
                }
                using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
                var review = new DirectCalibrationReview(diagnosticLogger, assessment, policy).Review(folder.FullName, copy, digest,
                    output, token, ledger, reviewBalances: ledger != null && File.Exists(Path.Combine(folder.FullName, "report.json")), publication: publication);
                return new ReviewResult(review, output.ToString(), ledger != null, !string.IsNullOrEmpty(pin));
            }, token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkReviewService.ReviewAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

internal sealed class BenchmarkResources(ILogger diagnosticLogger)
{
    internal string Text(string name)
    {
        try
        {
            using var stream = typeof(BenchmarkResources).Assembly.GetManifestResourceStream($"LocalGPT.Nuts.{name}.json")
                ?? throw new InvalidDataException("A packaged benchmark reference is missing.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkResources.Text failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal StockLedger Ledger()
    {
        try
        {
            return JsonSerializer.Deserialize<StockLedger>(Text("StockLedger"), JsonSerializerOptions.Web)
        ?? throw new InvalidDataException("The stock ledger is missing.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("BenchmarkResources.Ledger failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
