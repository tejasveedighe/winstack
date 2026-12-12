using Microsoft.EntityFrameworkCore;
using WinStack.Models;

namespace WinStack.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Stack> Stacks => Set<Stack>();
    public DbSet<StackVersion> StackVersions => Set<StackVersion>();

    public DbSet<Win> Wins => Set<Win>();

    public DbSet<RegularWin> RegularWins => Set<RegularWin>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var regularWin = modelBuilder.Entity<RegularWin>();
        regularWin.HasQueryFilter(win => !win.Deleted)
            .Property(x => x.Description)
            .IsRequired()
            .HasMaxLength(Win.MaxDescriptionLength);
        regularWin.Property(x => x.UpdatedAt)
            .HasConversion(
                value => value,
                value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null
            );

        var stack = modelBuilder.Entity<Stack>();
        stack.HasQueryFilter(item => !item.Deleted);
        stack.Property(item => item.Name).IsRequired().HasMaxLength(Stack.MaxNameLength);
        stack.Property(item => item.CreatedAt)
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        stack.Property(item => item.UpdatedAt)
            .HasConversion(
                value => value,
                value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null
            );
        stack.HasIndex(item => item.IsArchived).IsUnique().HasFilter("IsArchived = 0 AND Deleted = 0");
        stack.HasIndex(item => new { item.CreatedAt, item.Id });
        stack.Property(item => item.RollOverAnchor)
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        var version = modelBuilder.Entity<StackVersion>();
        version.HasOne<Stack>().WithMany().HasForeignKey(item => item.StackId).OnDelete(DeleteBehavior.Restrict);
        version.HasIndex(item => new { item.StackId, item.VersionNumber }).IsUnique();
        version.Property(item => item.CreatedAt)
            .HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        var win = modelBuilder.Entity<Win>();
        win.HasQueryFilter(win => !win.Deleted);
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
