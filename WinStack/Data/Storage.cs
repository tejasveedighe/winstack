using Microsoft.EntityFrameworkCore;

namespace WinStack.Data;

public sealed class Storage(string sqlite, string? postgres) : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() => string.IsNullOrWhiteSpace(postgres)
        ? new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(sqlite).Options)
        : Server(postgres);

    public static PostgresContext Server(string connection) =>
        new(new DbContextOptionsBuilder<PostgresContext>().UseNpgsql(connection).Options);
}
