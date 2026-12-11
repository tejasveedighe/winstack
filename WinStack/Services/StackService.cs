using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Models;

namespace WinStack.Services;

public sealed record StackPreviewTile(Guid Id, string Description, string? Color, DateTime CreatedAt);

public sealed record StackSummary(
    Guid Id,
    string Name,
    int WinCount,
    DateTime CreatedAt,
    string? MostRepeatedWinDescription,
    int MostRepeatedWinCount,
    bool IsCurrent,
    IReadOnlyList<StackPreviewTile> PreviewTiles
);

public sealed record StackWindow(int StartIndex, IReadOnlyList<StackSummary> Stacks);

public sealed record StackVersionWindow(
    Stack Root, int Total, int SelectedNumber, RollOverPeriod Period, IReadOnlyList<Stack> Versions);

public sealed class StackService(IDbContextFactory<AppDbContext> factory, TimeProvider clock)
{
    private const int WindowSize = 50;
    private const int PreviewTileLimit = 20;

    public static readonly Guid DefaultStackId = new("00000000-0000-0000-0000-000000000001");

    internal static IQueryable<Stack> Current(AppDbContext db) =>
        db.Stacks.AsNoTracking().Where(stack => !stack.IsArchived);

    public async Task<Stack> ReadCurrentAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await Current(db).SingleAsync();
    }

    public async Task<Stack?> FindAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Stacks.AsNoTracking().SingleOrDefaultAsync(stack => stack.Id == id);
    }

    public async Task<StackVersionWindow?> GetVersionsWindowAsync(Guid stackId, int? number = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var stack = await db.Stacks.AsNoTracking().SingleOrDefaultAsync(item => item.Id == stackId);
        if (stack is null)
            return null;

        var rootId = stack.VersionRootId ?? stack.Id;
        var versions = db.Stacks.AsNoTracking().Where(item => item.VersionRootId == rootId || item.Id == rootId);
        var root = await versions.SingleAsync(item => item.Id == rootId);
        var latest = await versions.OrderByDescending(item => item.VersionNumber).FirstAsync();
        var total = latest.VersionNumber;
        var selected = number ?? total;
        var start = Math.Clamp(selected - (long)WindowSize / 2, 1, Math.Max(1, total - WindowSize + 1));
        var window = await versions.Where(item => item.VersionNumber >= start)
            .OrderBy(item => item.VersionNumber).Take(WindowSize).ToListAsync();
        await transaction.CommitAsync();
        return new StackVersionWindow(root, total, selected, latest.RollOverPeriod, window);
    }

    public async Task<bool> SetRollOverPeriodAsync(Guid id, RollOverPeriod period)
    {
        if (!Enum.IsDefined(period))
            throw new ArgumentOutOfRangeException(nameof(period));
        await using var db = await factory.CreateDbContextAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        return await db.Stacks.Where(stack => stack.Id == id).ExecuteUpdateAsync(update => update
            .SetProperty(stack => stack.UpdatedAt, stack => stack.RollOverPeriod == period ? stack.UpdatedAt : now)
            .SetProperty(stack => stack.RollOverPeriod, period)) == 1;
    }

    public async Task ApplyRollOverAsync(TimeZoneInfo timeZone)
    {
        await using var db = await factory.CreateDbContextAsync();
        // SQLite takes the write reservation before reading the current stack.
        await using var transaction = await db.Database.BeginTransactionAsync();
        var current = await Current(db).SingleOrDefaultAsync();
        if (current is null || current.RollOverPeriod == RollOverPeriod.None)
            return;

        var now = clock.GetUtcNow().UtcDateTime;
        var period = current.RollOverPeriod;
        var start = GetPeriodStart(now, timeZone, period);
        var previousStart = GetPeriodStart(current.UpdatedAt ?? current.CreatedAt, timeZone, period);
        if (start <= previousStart)
            return;

        var name = period switch
        {
            RollOverPeriod.Weekly => "Week of " + start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            RollOverPeriod.Monthly => start.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            _ => start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
        var rootId = current.VersionRootId ?? current.Id;
        var lastNumber = await db.Stacks.IgnoreQueryFilters()
            .Where(stack => stack.VersionRootId == rootId || stack.Id == rootId)
            .MaxAsync(stack => stack.VersionNumber);
        await ReplaceCurrentAsync(db, name, now, period, rootId, lastNumber + 1);
        await transaction.CommitAsync();
    }

    private static DateOnly GetPeriodStart(DateTime utc, TimeZoneInfo timeZone, RollOverPeriod period)
    {
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, timeZone));
        return period switch
        {
            RollOverPeriod.Daily => date,
            RollOverPeriod.Weekly => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
            RollOverPeriod.Monthly => new DateOnly(date.Year, date.Month, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(period)),
        };
    }

    public async Task<int> GetStackCountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return await db.Stacks.CountAsync(cancellationToken);
    }

    public async Task<int?> GetCurrentStackIndexAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var current = await Current(db).SingleOrDefaultAsync(cancellationToken);
        if (current is null)
            return null;

        var index = await db.Stacks.CountAsync(stack =>
            stack.CreatedAt < current.CreatedAt
            || (stack.CreatedAt == current.CreatedAt && stack.Id.CompareTo(current.Id) < 0),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return index;
    }

    public async Task<StackWindow> GetStackWindowAsync(int selectedIndex, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(selectedIndex);
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var total = await db.Stacks.CountAsync(cancellationToken);
        var start = Math.Clamp(selectedIndex - WindowSize / 2, 0, Math.Max(0, total - WindowSize));

        // Select the window first so the win aggregates and previews only cover those stacks.
        var rows = await db.Database.SqlQuery<StackSummaryRow>($"""
            WITH StackPage AS (
                SELECT Id, Name, CreatedAt, IsArchived
                FROM Stacks WHERE Deleted = 0
                ORDER BY CreatedAt, Id LIMIT {WindowSize} OFFSET {start}
            ), DescriptionCounts AS (
                SELECT w.StackId, w.Description, COUNT(*) AS RepeatCount,
                       MAX(w.CreatedAt) AS Latest
                FROM Wins w JOIN StackPage s ON w.StackId = s.Id
                WHERE w.Deleted = 0
                GROUP BY w.StackId, w.Description
            ), RankedDescriptions AS (
                SELECT *, SUM(RepeatCount) OVER (PARTITION BY StackId) AS WinCount,
                       ROW_NUMBER() OVER (
                           PARTITION BY StackId ORDER BY RepeatCount DESC, Latest DESC, Description
                       ) AS Rank
                FROM DescriptionCounts
            )
            SELECT s.Id, s.Name, s.CreatedAt, NOT s.IsArchived AS IsCurrent,
                   COALESCE(d.WinCount, 0) AS WinCount, d.Description AS MostRepeatedWinDescription,
                   COALESCE(d.RepeatCount, 0) AS MostRepeatedWinCount,
                   (
                       SELECT json_group_array(json_object(
                           'Id', Id, 'Description', Description, 'Color', Color,
                           'CreatedAt', replace(CreatedAt, ' ', 'T')
                       ))
                       FROM (
                           SELECT Id, Description, Color, CreatedAt FROM Wins
                           WHERE StackId = s.Id AND Deleted = 0
                           ORDER BY CreatedAt DESC, Id DESC LIMIT {PreviewTileLimit}
                       )
                   ) AS PreviewJson
            FROM StackPage s LEFT JOIN RankedDescriptions d ON d.StackId = s.Id AND d.Rank = 1
            ORDER BY s.CreatedAt, s.Id
            """).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var summaries = rows.Select(row => new StackSummary(
            row.Id, row.Name, row.WinCount, DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc),
            row.MostRepeatedWinDescription, row.MostRepeatedWinCount, row.IsCurrent,
            JsonSerializer.Deserialize<StackPreviewTile[]>(row.PreviewJson)!
                .Select(tile => tile with { CreatedAt = DateTime.SpecifyKind(tile.CreatedAt, DateTimeKind.Utc) })
                .ToArray()
        )).ToList();
        return new StackWindow(start, summaries);
    }

    private sealed class StackSummaryRow
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public DateTime CreatedAt { get; init; }
        public bool IsCurrent { get; init; }
        public int WinCount { get; init; }
        public string? MostRepeatedWinDescription { get; init; }
        public int MostRepeatedWinCount { get; init; }
        public required string PreviewJson { get; init; }
    }

    public async Task<bool> SetCurrentAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (!await db.Stacks.AnyAsync(stack => stack.Id == id))
            return false;

        var now = clock.GetUtcNow().UtcDateTime;
        await Current(db).Where(stack => stack.Id != id).ExecuteUpdateAsync(update => update
            .SetProperty(stack => stack.IsArchived, true)
            .SetProperty(stack => stack.UpdatedAt, now));
        await db.Stacks.Where(stack => stack.Id == id && stack.IsArchived).ExecuteUpdateAsync(update => update
            .SetProperty(stack => stack.IsArchived, false)
            .SetProperty(stack => stack.UpdatedAt, now));
        await transaction.CommitAsync();
        return true;
    }

    public async Task<Stack> CreateAsync(string name, RollOverPeriod period = RollOverPeriod.None)
    {
        if (!Enum.IsDefined(period))
            throw new ArgumentOutOfRangeException(nameof(period));

        var trimmed = name.Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("Enter a stack name.");
        if (trimmed.Length > Stack.MaxNameLength)
            throw new ArgumentException($"Keep your stack name to {Stack.MaxNameLength} characters or fewer.");

        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        var stack = await ReplaceCurrentAsync(db, trimmed, now, period);
        await transaction.CommitAsync();
        return stack;
    }

    private static async Task<Stack> ReplaceCurrentAsync(
        AppDbContext db, string name, DateTime now, RollOverPeriod period,
        Guid? versionRootId = null, int versionNumber = 1)
    {
        await Current(db).ExecuteUpdateAsync(update => update
            .SetProperty(stack => stack.IsArchived, true)
            .SetProperty(stack => stack.UpdatedAt, now));

        var stack = new Stack
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            CreatedAt = now,
            UpdatedAt = now,
            RollOverPeriod = period,
            VersionRootId = versionRootId,
            VersionNumber = versionNumber,
        };
        db.Stacks.Add(stack);
        await db.SaveChangesAsync();
        return stack;
    }
}
