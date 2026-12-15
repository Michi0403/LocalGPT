using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

internal static class TrainingChecks
{
    private sealed record Book(int Id, int Year, int BranchId, bool Hidden = false);

    private sealed class Library : DbContext
    {
        public DbSet<Book> Books => Set<Book>();
        public int CurrentBranch { get; set; }
        protected override void OnConfiguring(DbContextOptionsBuilder options) =>
            options.UseSqlite("Data Source=:memory:;Pooling=False");
        protected override void OnModelCreating(ModelBuilder builder) =>
            builder.Entity<Book>().HasQueryFilter("Branch", b => b.BranchId == CurrentBranch)
                .HasQueryFilter("Hidden", b => !b.Hidden);
    }

    // Only compile our own fixture expressions. Never execute text from a downloaded dataset.
    private static string Expect(string expected, object? actual, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (JsonSerializer.Serialize(actual) != expected) throw new InvalidDataException("Incorrect example result.");
        return expression;
    }

    private static void CheckPack(string name, params string[] answers)
    {
        var path = Path.Combine(AppContext.BaseDirectory, name, "1.0.0", "examples.jsonl");
        if (!File.ReadLines(path).Select(line => JsonSerializer.Deserialize<JsonElement>(line)
            .GetProperty("completion").GetString()).SequenceEqual(answers))
            throw new InvalidDataException("A published expression differs from the checked code.");
    }

    internal static void Verify()
    {
        using var db = new Library();
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        db.Books.AddRange(new Book(1, 2022, 1), new Book(4, 2019, 1, true), new Book(8, 2022, 1),
            new Book(11, 2026, 3, true), new Book(13, 2025, 3));
        db.SaveChanges();
        db.CurrentBranch = 1;
        CheckPack("library-visibility",
            Expect("2", db.Books.Count()),
            Expect("1", db.Books.IgnoreQueryFilters(["Hidden"]).Count(b => b.Hidden)),
            Expect("[8,4,1]", db.Books.IgnoreQueryFilters(["Hidden"]).OrderByDescending(b => b.Id).Select(b => b.Id).ToArray()),
            Expect("false", db.Books.Any(b => b.Id == 4)),
            Expect("true", db.Books.IgnoreQueryFilters(["Hidden"]).Any(b => b.Id == 4 && b.Hidden)),
            Expect("1", db.Books.Min(b => (int?)b.Id)));
        db.Database.EnsureDeleted();
        db.Database.CloseConnection();
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        db.ChangeTracker.Clear();
        db.Books.AddRange(new Book(7, 2018, 2), new Book(1, 2022, 2), new Book(8, 2022, 2), new Book(10, 2025, 2));
        db.SaveChanges();
        db.CurrentBranch = 2;
        CheckPack("library-paging",
            Expect("[7,1]", db.Books.OrderBy(b => b.Year).ThenBy(b => b.Id).Take(2).Select(b => b.Id).ToArray()),
            Expect("[8,10]", db.Books.Where(b => b.Year > 2022 || (b.Year == 2022 && b.Id > 1)).OrderBy(b => b.Year).ThenBy(b => b.Id).Take(2).Select(b => b.Id).ToArray()),
            Expect("[8,10]", db.Books.OrderBy(b => b.Year).ThenBy(b => b.Id).Skip(2).Take(2).Select(b => b.Id).ToArray()),
            Expect("[10,8,1]", db.Books.OrderByDescending(b => b.Year).ThenByDescending(b => b.Id).Take(3).Select(b => b.Id).ToArray()),
            Expect("[8]", db.Books.Where(b => b.Year == 2022 && b.Id > 1).OrderBy(b => b.Id).Take(2).Select(b => b.Id).ToArray()),
            Expect("1", db.Books.Where(b => b.Year < 2022 || (b.Year == 2022 && b.Id < 8)).OrderByDescending(b => b.Year).ThenByDescending(b => b.Id).Select(b => (int?)b.Id).FirstOrDefault()));
        Console.WriteLine("Both public packs match 12 compiled expressions and their SQLite results.");
    }
}
