using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Models;

namespace WinStack.Services;

public sealed record WinWindow(int Total, List<Win> Wins);

public sealed class WinService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const int PageSize = 30;

    public async Task<WinWindow> ReadAsync(int limit)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var total = await db.Wins.CountAsync();
        var wins = await Ordered(db, null).Take(limit).ToListAsync();
        await transaction.CommitAsync();
        return new WinWindow(total, wins);
    }

    public async Task<List<Win>> ReadOlderAsync(Win before)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await Ordered(db, before).Take(PageSize).ToListAsync();
    }

    private static IQueryable<Win> Ordered(AppDbContext db, Win? before)
    {
        var wins = db.Wins.AsNoTracking();
        if (before is not null)
        {
            wins = wins.Where(win => win.CreatedAt < before.CreatedAt ||
                (win.CreatedAt == before.CreatedAt && win.Id.CompareTo(before.Id) < 0));
        }

        return wins.OrderByDescending(win => win.CreatedAt).ThenByDescending(win => win.Id);
    }

    public async Task<Win> CreateAsync(string description)
    {
        var win = new Win
        {
            Id = Guid.CreateVersion7(),
            Description = Validate(description),
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };

        await using var db = await factory.CreateDbContextAsync();
        db.Wins.Add(win);
        await db.SaveChangesAsync();
        return win;
    }

    public async Task<bool> EditAsync(Guid id, string description)
    {
        var trimmed = Validate(description);
        await using var db = await factory.CreateDbContextAsync();
        var updatedAt = clock.GetUtcNow().UtcDateTime;
        return await db.Wins.Where(win => win.Id == id).ExecuteUpdateAsync(update => update
            .SetProperty(win => win.Description, trimmed)
            .SetProperty(win => win.UpdatedAt, updatedAt)) != 0;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Wins.Where(win => win.Id == id).ExecuteDeleteAsync() != 0;
    }

    public static string Validate(string description)
    {
        var trimmed = description.Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("Enter an accomplishment.");
        if (trimmed.Length > Win.MaxDescriptionLength)
            throw new ArgumentException($"Keep your win to {Win.MaxDescriptionLength} characters or fewer.");
        return trimmed;
    }
}
