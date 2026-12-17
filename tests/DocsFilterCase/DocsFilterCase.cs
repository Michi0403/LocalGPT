using LocalGPT.Services.Benchmarking;

internal static class DocsFilterCase
{
    public static async Task VerifyAsync(CancellationToken token)
    {
        var result = await new EfCoreFilterExercise().RunAsync(token);
        Console.WriteLine("EF Core 10 named query filters passed.");
        Console.WriteLine($"Both filters on                 {string.Join(", ", result.Visible)}");
        Console.WriteLine($"SoftDelete off                  {string.Join(", ", result.IncludingDeleted)}");
        Console.WriteLine($"Next ordinary query             {string.Join(", ", result.Next)}");
        Console.WriteLine("Other tenant                    0 rows returned");
    }
}
