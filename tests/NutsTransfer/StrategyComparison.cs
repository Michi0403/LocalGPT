using System.Text.Json;

namespace LocalGPT.Services.NutsComparison;

internal sealed partial class StrategyComparison
{
    internal int Run(string[] args)
    {
        if (args is not ["--strategies", _, _] and not ["--strategies", _, _, _] and not ["--strategy-pages", _, _, _])
        {
            Console.Error.WriteLine("Usage: --strategies PLAN.json PINNED_SHA256 [RECEIPTS.json]");
            Console.Error.WriteLine("       --strategy-pages DIRECTORY PLAN_SHA256 EVIDENCE_SHA256");
            return 2;
        }
        try
        {
            if (args[0] == "--strategy-pages")
            {
                var paged = EvaluatePages(args[1], args[2], args[3]);
                Console.WriteLine(JsonSerializer.Serialize(paged, Json));
                return paged.MeetsThresholds ? 0 : 1;
            }
            var raw = File.ReadAllBytes(args[1]);
            var rows = args.Length == 3 ? [] : JsonSerializer.Deserialize<StrategyReceipt[]>(File.ReadAllBytes(args[3]), Json)
                ?? throw new InvalidDataException("Missing receipt array.");
            var result = Evaluate(raw, args[2], rows);
            Console.WriteLine(JsonSerializer.Serialize(result, Json));
            return args.Length == 3 || result.MeetsThresholds ? 0 : 1;
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(error is InvalidDataException ? error.Message : "Cannot read the strict comparison input.");
            return 2;
        }
    }

    // Both pins come from independent operator approvals, never from the exported pages.
    internal StrategyReport EvaluatePages(string folder, string planPin, string evidencePin)
    {
        if (!Digest(planPin) || !Digest(evidencePin)) throw new InvalidDataException("Supply both approved digests.");
        var files = Directory.EnumerateFiles(folder, "*.json").Take(60001).Count();
        if (files is < 2 or > 60000) throw new InvalidDataException("Invalid strategy page count.");
        var families = new List<StrategyFamily>();
        var receipts = new List<StrategyReceipt>();
        StrategyPlan? common = null;
        int familyCount = 0, receiptCount = 0;
        for (int page = 0; page < files; page++)
        {
            var file = new FileInfo(Path.Combine(folder, $"{page}.json"));
            if (!file.Exists || file.LinkTarget != null || file.Length is < 1 or > 4194304)
                throw new InvalidDataException("Missing, linked or oversized strategy page.");
            var part = JsonSerializer.Deserialize<StrategyPage>(File.ReadAllBytes(file.FullName), Json) ??
                throw new InvalidDataException("Empty strategy page.");
            var header = part.Plan with { Families = Array.Empty<StrategyFamily>() };
            if (page == 0)
            {
                common = header;
                familyCount = part.FamilyCount;
                receiptCount = part.ReceiptCount;
            }
            if (part.Page != page || part.PageCount != files || header != common ||
                familyCount is < 51 or > 10000 || receiptCount is < 0 or > 3000000 ||
                (Math.Max(familyCount, receiptCount) + 49) / 50 != files ||
                part.FamilyCount != familyCount || part.ReceiptCount != receiptCount ||
                !Same(part.PlanSha256, planPin) || !Same(part.EvidenceSha256, evidencePin) ||
                part.Plan.Families.Length != Math.Clamp(familyCount - page * 50, 0, 50) ||
                part.Receipts.Length != Math.Clamp(receiptCount - page * 50, 0, 50))
                throw new InvalidDataException("Unmatched strategy page or inconsistent approval.");
            families.AddRange(part.Plan.Families);
            receipts.AddRange(part.Receipts);
        }
        if (!Same(EvidencePin(planPin, receipts), evidencePin))
            throw new InvalidDataException("The measurements differ from the approved assessment.");
        var plan = common! with { Families = families.ToArray() };
        return Evaluate(JsonSerializer.SerializeToUtf8Bytes(plan, Json), planPin, receipts.ToArray());
    }
}
