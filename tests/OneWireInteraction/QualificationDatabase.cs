using LocalGPT.BusinessObjects.EFCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

internal static class QualificationDatabase
{
    // Read an existing profile without starting the app, applying migrations or registering hosted services.
    internal static LocalGptMemoryDbContext OpenReadOnly(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.LinkTarget != null)
            throw new InvalidDataException("Supply an existing local database file.");
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = file.FullName, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 1
        };
        var options = new DbContextOptionsBuilder<LocalGptMemoryDbContext>()
            .UseSqlite(connection.ToString()).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options;
        return new LocalGptMemoryDbContext(options);
    }
}
