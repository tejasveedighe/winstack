using Microsoft.EntityFrameworkCore;
using WinStack.Models;

namespace WinStack.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Win> Wins => Set<Win>();

    public DbSet<RegularWin> RegularWins => Set<RegularWin>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RegularWin>().Property(x => x.Description)
            .IsRequired().HasMaxLength(Win.MaxDescriptionLength);

        var win = modelBuilder.Entity<Win>();
        win.Property(x => x.Description).IsRequired().HasMaxLength(Win.MaxDescriptionLength);
        win.Property(x => x.CreatedAt).HasConversion(
            value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        win.Property(x => x.UpdatedAt).HasConversion(
            value => value, value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null);
        win.HasIndex(x => new { x.CreatedAt, x.Id }).IsDescending(true, true);
    }
}
