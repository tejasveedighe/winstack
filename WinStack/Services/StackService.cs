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
    Stack Root, int Total, int SelectedNumber, RollOverPeriod Period, IReadOnlyList<StackVersion> Versions);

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

        var versions = db.StackVersions.AsNoTracking().Where(item => item.StackId == stack.Id);
        var total = await versions.MaxAsync(item => item.VersionNumber);
        var selected = number ?? await versions.Where(item => item.Id == stack.ActiveStackVersionId)
            .Select(item => item.VersionNumber).SingleAsync();
        var start = Math.Clamp(selected - (long)WindowSize / 2, 1, Math.Max(1, total - WindowSize + 1));
        var window = await versions.Where(item => item.VersionNumber >= start)
            .OrderBy(item => item.VersionNumber).Take(WindowSize).ToListAsync();
        await transaction.CommitAsync();
        return new StackVersionWindow(stack, total, selected, stack.RollOverPeriod, window);
    }

    public async Task<bool> SetRollOverPeriodAsync(Guid id, RollOverPeriod period, string? zone = null)
    {
        if (zone != null) TimeZoneInfo.FindSystemTimeZoneById(zone);
        if (!Enum.IsDefined(period))
            throw new ArgumentOutOfRangeException(nameof(period));
        await using var db = await factory.CreateDbContextAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        return await db.Stacks.Where(stack => stack.Id == id).ExecuteUpdateAsync(update => update
            .SetProperty(stack => stack.UpdatedAt, stack => stack.RollOverPeriod == period && (zone == null || stack.TimeZoneId == zone) ? stack.UpdatedAt : now)
            .SetProperty(stack => stack.RollOverAnchor, stack => stack.RollOverPeriod == period && (zone == null || stack.TimeZoneId == zone) ? stack.RollOverAnchor : now)
            .SetProperty(stack => stack.TimeZoneId, stack => zone ?? stack.TimeZoneId)
            .SetProperty(stack => stack.RollOverPeriod, period)) == 1;
    }

    public async Task ApplyRollOverAsync(TimeZoneInfo? overrideZone = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        // Reserve the SQLite writer before reading version numbers and schedule anchors.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await EnsureCurrentVersionAsync(db, clock.GetUtcNow().UtcDateTime, overrideZone);
        await transaction.CommitAsync();
    }

    internal static async Task EnsureCurrentVersionAsync(AppDbContext db, DateTime now, TimeZoneInfo? overrideZone = null)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1940851)");
        var scheduled = await db.Stacks.Where(stack => stack.RollOverPeriod != RollOverPeriod.None)
            .Select(stack => new
            {
                Stack = stack,
                Last = db.StackVersions.Where(v => v.StackId == stack.Id).Max(v => v.VersionNumber)
            }).ToListAsync();

        foreach (var item in scheduled)
        {
            var stack = item.Stack;
            var timeZone = overrideZone ?? TimeZoneInfo.FindSystemTimeZoneById(stack.TimeZoneId);
            var period = stack.RollOverPeriod;
            var end = PeriodCalculator.GetPeriodStart(now, timeZone, period);
            var start = PeriodCalculator.GetPeriodStart(stack.RollOverAnchor, timeZone, period);
            var number = item.Last;
            while (start < end)
            {
                start = period switch
                {
                    RollOverPeriod.Monthly => start.AddMonths(1),
                    RollOverPeriod.Weekly => start.AddDays(7),
                    _ => start.AddDays(1),
                };
                var midnight = start.ToDateTime(TimeOnly.MinValue);
                // Some zones advance their clocks at midnight.
                while (timeZone.IsInvalidTime(midnight))
                    midnight = midnight.AddMinutes(1);
                AppendVersion(db, stack, ++number, TimeZoneInfo.ConvertTimeToUtc(midnight, timeZone), now);
            }
        }
        await db.SaveChangesAsync();
    }

    public async Task<bool> SetCurrentVersionAsync(Guid stackId, Guid versionId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        return await db.Stacks.Where(stack => stack.Id == stackId &&
                db.StackVersions.Any(version => version.StackId == stack.Id && version.Id == versionId))
            .ExecuteUpdateAsync(update => update
                .SetProperty(stack => stack.ActiveStackVersionId, versionId)
                .SetProperty(stack => stack.UpdatedAt, now)) == 1;
    }

    public async Task<StackVersion> AddVersionAsync(Guid stackId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var stack = await db.Stacks.SingleAsync(item => item.Id == stackId);
        var last = await db.StackVersions.Where(v => v.StackId == stackId).MaxAsync(v => v.VersionNumber);
        var now = clock.GetUtcNow().UtcDateTime;
        var version = AppendVersion(db, stack, last + 1, now, now);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return version;
    }

    private static StackVersion AppendVersion(AppDbContext db, Stack stack, int number, DateTime createdAt, DateTime now)
    {
        var version = new StackVersion
        {
            Id = number == 1 ? stack.Id : Guid.CreateVersion7(),
            StackId = stack.Id,
            VersionNumber = number,
            CreatedAt = createdAt,
        };
        db.StackVersions.Add(version);
        stack.ActiveStackVersionId = version.Id;
        stack.RollOverAnchor = now;
        stack.UpdatedAt = now;
        return version;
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
        await EnsureCurrentVersionAsync(db, clock.GetUtcNow().UtcDateTime);
        var total = await db.Stacks.CountAsync(cancellationToken);
        var start = Math.Clamp(selectedIndex - WindowSize / 2, 0, Math.Max(0, total - WindowSize));

        if (db.Database.IsNpgsql())
        {
            var page = await db.Stacks.OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
                .Skip(start).Take(WindowSize).ToListAsync(cancellationToken);
            var ids = page.Select(s => s.ActiveStackVersionId).ToArray();
            var query = db.Wins.Where(w => ids.Contains(w.StackVersionId));
            var groups = await query.GroupBy(w => new { w.StackVersionId, w.Description })
                .Select(g => new { g.Key.StackVersionId, g.Key.Description, Count = g.Count(), Last = g.Max(w => w.CreatedAt) })
                .ToListAsync(cancellationToken);
            var tiles = await query.GroupBy(w => w.StackVersionId)
                .Select(g => g.OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id).Take(PreviewTileLimit).ToList())
                .ToListAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new StackWindow(start, page.Select(stack =>
            {
                var counts = groups.Where(g => g.StackVersionId == stack.ActiveStackVersionId).ToList();
                var top = counts.OrderByDescending(g => g.Count).ThenByDescending(g => g.Last).ThenBy(g => g.Description).FirstOrDefault();
                return new StackSummary(stack.Id, stack.Name, counts.Sum(g => g.Count), stack.CreatedAt,
                    top?.Description, top?.Count ?? 0, !stack.IsArchived,
                    tiles.SelectMany(t => t).Where(w => w.StackVersionId == stack.ActiveStackVersionId)
                        .Select(w => new StackPreviewTile(w.Id, w.Description, w.Color, w.CreatedAt)).ToList());
            }).ToList());
        }

        // Select the window first so the win aggregates and previews only cover those stacks.
        var rows = await db.Database.SqlQuery<StackSummaryRow>($"""
            WITH StackPage AS (
                SELECT Id, Name, CreatedAt, IsArchived, ActiveStackVersionId
                FROM Stacks WHERE Deleted = 0
                ORDER BY CreatedAt, Id LIMIT {WindowSize} OFFSET {start}
            ), DescriptionCounts AS (
                SELECT w.StackVersionId, w.Description, COUNT(*) AS RepeatCount,
                       MAX(w.CreatedAt) AS Latest
                FROM Wins w JOIN StackPage s ON w.StackVersionId = s.ActiveStackVersionId
                WHERE w.Deleted = 0
                GROUP BY w.StackVersionId, w.Description
            ), RankedDescriptions AS (
                SELECT *, SUM(RepeatCount) OVER (PARTITION BY StackVersionId) AS WinCount,
                       ROW_NUMBER() OVER (
                           PARTITION BY StackVersionId ORDER BY RepeatCount DESC, Latest DESC, Description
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
                           WHERE StackVersionId = s.ActiveStackVersionId AND Deleted = 0
                           ORDER BY CreatedAt DESC, Id DESC LIMIT {PreviewTileLimit}
                       )
                   ) AS PreviewJson
            FROM StackPage s LEFT JOIN RankedDescriptions d ON d.StackVersionId = s.ActiveStackVersionId AND d.Rank = 1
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
        await Current(db).ExecuteUpdateAsync(update => update
            .SetProperty(stack => stack.IsArchived, true)
            .SetProperty(stack => stack.UpdatedAt, now));

        var stack = new Stack
        {
            Id = Guid.CreateVersion7(),
            Name = trimmed,
            UserId = await db.Users.Select(u => u.Id).SingleOrDefaultAsync(),
            CreatedAt = now,
            UpdatedAt = now,
            RollOverPeriod = period,
        };
        db.Stacks.Add(stack);
        AppendVersion(db, stack, 1, now, now);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return stack;
    }
}
