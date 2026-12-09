using Microsoft.EntityFrameworkCore;
using WinStack.Models;

namespace WinStack.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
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
        win.HasIndex(x => new { x.CreatedAt, x.Id }).IsDescending(true, true);
    }
}
