using Microsoft.EntityFrameworkCore;

internal static class DocsFilterCase
{
    private sealed record Note(int Id, int Tenant, bool Deleted);

    private sealed class Notes(int tenant) : DbContext
    {
        public DbSet<Note> Rows => Set<Note>();
        public int CurrentTenant { get; } = tenant;

        protected override void OnConfiguring(DbContextOptionsBuilder options) =>
            options.UseSqlite("Data Source=:memory:;Pooling=False");

        protected override void OnModelCreating(ModelBuilder builder) =>
            builder.Entity<Note>()
                .HasQueryFilter("Tenant", row => row.Tenant == CurrentTenant)
                .HasQueryFilter("SoftDelete", row => !row.Deleted);
    }

    public static async Task VerifyAsync(CancellationToken token)
    {
        await using var notes = new Notes(tenant: 1);
        await notes.Database.OpenConnectionAsync(token);
        await notes.Database.EnsureCreatedAsync(token);
        notes.Rows.AddRange(new Note(1, 1, false), new Note(2, 1, true),
            new Note(3, 2, false), new Note(4, 2, true));
        await notes.SaveChangesAsync(token);
        notes.ChangeTracker.Clear();

        var query = notes.Rows.AsNoTracking().OrderBy(row => row.Id);
        var visible = await query.Select(row => row.Id).ToArrayAsync(token);
        var includingDeleted = await query.IgnoreQueryFilters(["SoftDelete"])
            .Select(row => row.Id).ToArrayAsync(token);
        var next = await query.Select(row => row.Id).ToArrayAsync(token);
        if (!visible.SequenceEqual([1]) || !includingDeleted.SequenceEqual([1, 2]) || !next.SequenceEqual([1]))
            throw new InvalidOperationException("The selected query must include the deleted note only for its tenant.");
        Console.WriteLine("EF Core 10 named query filters passed.");
        Console.WriteLine($"Both filters on                 {string.Join(", ", visible)}");
        Console.WriteLine($"SoftDelete off                  {string.Join(", ", includingDeleted)}");
        Console.WriteLine($"Next ordinary query             {string.Join(", ", next)}");
        Console.WriteLine("Other tenant                    0 rows returned");
    }
}
