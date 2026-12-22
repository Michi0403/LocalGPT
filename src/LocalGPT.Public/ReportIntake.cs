using LocalGPT.Learning.Exchange;

namespace LocalGPT.PublicSite.Services.Training;

// This offline command validates the original bytes. There is deliberately no public write endpoint.
/// <summary>Verifies an offline report against its original submission.</summary>
internal sealed class ReportIntake(ILogger<ReportIntake> diagnosticLogger, CouncilExchange exchange)
{
    internal async Task<int> CheckAsync(string[] args)
    {
        try
        {
            try
            {
                if (args.Length is not (2 or 3)) throw new InvalidDataException();
                var bytes=await ReadAsync(args[1]);
                var report=exchange.Read<CouncilPacket>(bytes);
                exchange.Verify(report);
                if (args.Length==3)
                {
                    var proof=await ReadAsync(args[2]);
                    Console.WriteLine("Countersigner fingerprint {0}",exchange.CheckWitness(bytes,proof));
                }
                Console.WriteLine("Chain valid. Run key {0}",report.Header.KeyId);
                if (report.Rows.Any(row=>row.Review.Verdict=="hold"))
                {
                    Console.Error.WriteLine("Held for review. Resolve disputed checks before proposing this card.");
                    return 2;
                }
                Console.WriteLine("Self-reported. Check the original evidence and identities before adding this card.");
                Console.WriteLine(System.Text.Encoding.UTF8.GetString(exchange.Write(report.Header.Card)));
                return 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or FormatException or System.Text.Json.JsonException or System.Security.Cryptography.CryptographicException)
            {
                Console.Error.WriteLine("Invalid or unreadable report or proof. No record added.");
                return 1;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ReportIntake.CheckAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<byte[]> ReadAsync(string path)
    {
        try
        {
            var file=new FileInfo(path);
            if (!file.Exists || file.LinkTarget!=null || file.Length is <1 or >CouncilExchange.Limit)
                throw new InvalidDataException();
            await using var stream=file.OpenRead();
            var size=stream.Length;
            if (size is <1 or >CouncilExchange.Limit) throw new InvalidDataException();
            var data=new byte[size];
            await stream.ReadExactlyAsync(data);
            return data;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ReportIntake.ReadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
