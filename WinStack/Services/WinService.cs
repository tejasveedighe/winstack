using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Models;

namespace WinStack.Services;

public sealed record WinWindow(int Total, List<Win> Wins);

public sealed class WinService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    public const int PageSize = 30;

    public async Task<WinWindow> ReadAsync(int limit, Guid? stackVersionId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable
        );
        if (stackVersionId is null) await StackService.EnsureCurrentVersionAsync(db, clock.GetUtcNow().UtcDateTime);
        var id = stackVersionId ?? await CurrentStackVersionIdAsync(db);
        var stackWins = db.Wins.AsNoTracking().Where(win => win.StackVersionId == id);
        var total = await stackWins.CountAsync();
        var wins = await Ordered(stackWins, null).Take(limit).ToListAsync();
        await transaction.CommitAsync();
        return new WinWindow(total, wins);
    }

    public async Task<List<Win>> ReadOlderAsync(Win before)
    {
        await using var db = await factory.CreateDbContextAsync();
        var stackWins = db.Wins.AsNoTracking().Where(win => win.StackVersionId == before.StackVersionId);
        return await Ordered(stackWins, before).Take(PageSize).ToListAsync();
    }

    private static IQueryable<Win> Ordered(IQueryable<Win> wins, Win? before)
    {
        if (before is not null)
        {
            wins = wins.Where(win =>
                win.CreatedAt < before.CreatedAt
                || (win.CreatedAt == before.CreatedAt && win.Id.CompareTo(before.Id) < 0)
            );
        }

        return wins.OrderByDescending(win => win.CreatedAt).ThenByDescending(win => win.Id);
    }

    public async Task<Win> CreateAsync(string description, string? color = null, Guid? stackVersionId = null, Guid? stackId = null)
    {
        ValidateColor(color);
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var win = await CreateAsync(db, description, color, stackVersionId, stackId);
        await transaction.CommitAsync();
        return win;
    }

    private async Task<Win> CreateAsync(AppDbContext db, string description, string? color, Guid? stackVersionId, Guid? stackId = null)
    {
        await StackService.EnsureCurrentVersionAsync(db, clock.GetUtcNow().UtcDateTime);
        var currentId = await CurrentStackVersionIdAsync(db);
        if ((stackVersionId is { } expectedId && expectedId != currentId)
            || (stackId.HasValue && !await StackService.Current(db).AnyAsync(s => s.Id == stackId)))
            throw new ArgumentException("This stack has been archived. Reload the page to add a win.");

        var now = clock.GetUtcNow().UtcDateTime;
        var win = new Win
        {
            Id = Guid.CreateVersion7(),
            StackVersionId = currentId,
            Description = Validate(description),
            Color = color,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Wins.Add(win);
        await db.SaveChangesAsync();
        return win;
    }

    public async Task<List<RegularWin>> ReadRegularWinsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.RegularWins.AsNoTracking().OrderBy(win => win.Id).ToListAsync();
    }

    public static List<RegularWin> FindMatchingPresets(IEnumerable<RegularWin> presets, string description)
    {
        var words = DescriptionWords(description);
        return presets.Where(preset =>
        {
            var other = DescriptionWords(preset.Description);
            return words.IsSubsetOf(other) || other.IsSubsetOf(words);
        }).ToList();
    }

    private static HashSet<string> DescriptionWords(string description)
    {
        var normalized = description.Trim().Normalize();
        var words = Regex.Matches(normalized, @"[\p{L}\p{N}][\p{L}\p{M}\p{N}]*")
            .Select(match => match.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // An empty set would match every win for an emoji-only description.
        if (words.Count == 0)
            words.Add(normalized);
        return words;
    }

    public async Task<RegularWin> CreateRegularWinAsync(string description, string? color = null)
    {
        ValidateColor(color);
        var win = new RegularWin
        {
            Id = Guid.CreateVersion7(),
            Description = Validate(description),
            Color = color,
            UpdatedAt = clock.GetUtcNow().UtcDateTime,
        };
        await using var db = await factory.CreateDbContextAsync();
        win.UserId = db.OwnerId;
        db.RegularWins.Add(win);
        await db.SaveChangesAsync();
        return win;
    }

    public async Task<Win?> LogRegularWinAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable
        );
        var template = await db.RegularWins.SingleOrDefaultAsync(item => item.Id == id);
        if (template is null)
            return null;

        var win = await CreateAsync(db, template.Description, template.Color, null);
        await transaction.CommitAsync();
        return win;
    }

    public async Task<bool> SetRegularWinColorAsync(Guid id, string? color)
    {
        ValidateColor(color);
        await using var db = await factory.CreateDbContextAsync();
        var updatedAt = clock.GetUtcNow().UtcDateTime;
        return await db
                .RegularWins.Where(win => win.Id == id)
                .ExecuteUpdateAsync(update =>
                    update
                        .SetProperty(win => win.Color, color)
                        .SetProperty(win => win.UpdatedAt, updatedAt)
                ) != 0;
    }

    public async Task DeleteRegularWinAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var updatedAt = clock.GetUtcNow().UtcDateTime;
        await db
            .RegularWins.Where(win => win.Id == id)
            .ExecuteUpdateAsync(update =>
                update
                    .SetProperty(win => win.Deleted, true)
                    .SetProperty(win => win.UpdatedAt, updatedAt)
            );
    }

    public async Task<bool> EditAsync(Guid id, string description)
    {
        var trimmed = Validate(description);
        await using var db = await factory.CreateDbContextAsync();
        var updatedAt = clock.GetUtcNow().UtcDateTime;
        return await db
                .Wins.Where(win => win.Id == id)
                .ExecuteUpdateAsync(update =>
                    update
                        .SetProperty(win => win.Description, trimmed)
                        .SetProperty(win => win.UpdatedAt, updatedAt)
                ) != 0;
    }

    public async Task<bool> SetColorAsync(Guid id, string? color)
    {
        ValidateColor(color);
        await using var db = await factory.CreateDbContextAsync();
        var updatedAt = clock.GetUtcNow().UtcDateTime;
        return await db
                .Wins.Where(win => win.Id == id)
                .ExecuteUpdateAsync(update =>
                    update
                        .SetProperty(win => win.Color, color)
                        .SetProperty(win => win.UpdatedAt, updatedAt)
                ) != 0;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var updatedAt = clock.GetUtcNow().UtcDateTime;
        return await db
                .Wins.Where(win => win.Id == id)
                .ExecuteUpdateAsync(update =>
                    update
                        .SetProperty(win => win.Deleted, true)
                        .SetProperty(win => win.UpdatedAt, updatedAt)
                ) != 0;
    }

    private static Task<Guid> CurrentStackVersionIdAsync(AppDbContext db) =>
        StackService.Current(db).Select(stack => stack.ActiveStackVersionId).SingleAsync();

    private static void ValidateColor(string? color)
    {
        if (color is not null && WinPalette.GetHex(color) is null)
            throw new ArgumentException("Choose a palette color or a six-digit hexadecimal color.");
    }

    public static string Validate(string description)
    {
        var trimmed = description.Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("Enter an accomplishment.");
        if (trimmed.Length > Win.MaxDescriptionLength)
            throw new ArgumentException(
                $"Keep your win to {Win.MaxDescriptionLength} characters or fewer."
            );
        return trimmed;
    }
}
