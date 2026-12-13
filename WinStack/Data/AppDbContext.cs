using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using WinStack.Models;

namespace WinStack.Data;

public class AppDbContext : IdentityDbContext<IdentityUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    protected AppDbContext(DbContextOptions options) : base(options) { }

    public string? OwnerId { get; internal set; }
    internal bool AllOwners { get; set; }

    public DbSet<Stack> Stacks => Set<Stack>();
    public DbSet<StackVersion> StackVersions => Set<StackVersion>();

    public DbSet<Win> Wins => Set<Win>();

    public DbSet<RegularWin> RegularWins => Set<RegularWin>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Stack>().Property(s => s.TimeZoneId).HasDefaultValue("UTC");
        var regularWin = modelBuilder.Entity<RegularWin>();
        regularWin.HasQueryFilter("Owner", w => AllOwners || w.UserId == OwnerId)
            .HasQueryFilter("Visible", win => !win.Deleted)
            .Property(x => x.Description)
            .IsRequired()
            .HasMaxLength(Win.MaxDescriptionLength);
        regularWin.Property(x => x.UpdatedAt)
            .HasConversion(
                value => value,
                value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null
            );

        var stack = modelBuilder.Entity<Stack>();
        stack.HasQueryFilter("Owner", s => AllOwners || s.UserId == OwnerId)
            .HasQueryFilter("Visible", item => !item.Deleted);
        stack.Property(item => item.Name).IsRequired().HasMaxLength(Stack.MaxNameLength);
        stack.Property(item => item.CreatedAt)
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        stack.Property(item => item.UpdatedAt)
            .HasConversion(
                value => value,
                value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null
            );
        const string active = "NOT \"IsArchived\" AND NOT \"Deleted\"";
        stack.HasIndex(s => s.UserId).IsUnique().HasFilter(active);
        stack.HasIndex(s => s.IsArchived).IsUnique().HasFilter(active + " AND \"UserId\" IS NULL");
        stack.HasIndex(item => new { item.CreatedAt, item.Id });
        stack.Property(item => item.RollOverAnchor)
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        var version = modelBuilder.Entity<StackVersion>();
        version.HasQueryFilter("Owner", v => Stacks.Any(s => s.Id == v.StackId));
        version.HasOne<Stack>().WithMany().HasForeignKey(item => item.StackId).OnDelete(DeleteBehavior.Restrict);
        version.HasIndex(item => new { item.StackId, item.VersionNumber }).IsUnique();
        version.Property(item => item.CreatedAt)
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        var win = modelBuilder.Entity<Win>();
        win.HasQueryFilter("Owner", w => StackVersions.Any(v => v.Id == w.StackVersionId))
            .HasQueryFilter("Visible", win => !win.Deleted);
        win.Property(x => x.Description).IsRequired().HasMaxLength(Win.MaxDescriptionLength);
        win.Property(x => x.CreatedAt)
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        win.Property(x => x.UpdatedAt)
            .HasConversion(
                value => value,
                value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null
            );
        win.HasOne(x => x.StackVersion).WithMany().HasForeignKey(x => x.StackVersionId).OnDelete(DeleteBehavior.Restrict);
        win.HasIndex(x => new { x.StackVersionId, x.CreatedAt, x.Id }).IsDescending(false, true, true);
    }
}

public sealed class PostgresContext(DbContextOptions<PostgresContext> options) : AppDbContext(options);

public sealed class PostgresDesignFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<PostgresContext>
{
    public PostgresContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PostgresContext>().UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Postgres") ?? "Host=localhost;Database=winstack").Options);
}

public sealed class SqliteDesignFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var directory = Path.GetFullPath(Environment.GetEnvironmentVariable("Storage__Directory") ?? "data");
        Directory.CreateDirectory(directory);
        var connection = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, "winstack.db")
        };
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection.ToString()).Options);
    }
}
