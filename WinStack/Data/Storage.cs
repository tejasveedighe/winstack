using Microsoft.EntityFrameworkCore;

namespace WinStack.Data;

public sealed class Storage(string sqlite, string? postgres) : IDbContextFactory<AppDbContext>
{
    private string? OwnerId { get; init; }

    public Storage ForUser(string userId) => new(sqlite, postgres) { OwnerId = userId };

    public AppDbContext CreateDbContext()
    {
        AppDbContext db = string.IsNullOrWhiteSpace(postgres)
            ? new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(sqlite).Options)
            : Server(postgres);
        db.OwnerId = OwnerId;
        return db;
    }

    public static PostgresContext Server(string connection) =>
        new(new DbContextOptionsBuilder<PostgresContext>().UseNpgsql(connection).Options);
}
