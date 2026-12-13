using System.Data;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Models;

namespace WinStack.Services;

public sealed record Archive(int Format, List<Stack> Stacks, List<StackVersion> Versions,
    List<Win> Wins, List<RegularWin> RegularWins)
{
    public void Validate()
    {
        static bool Unique(IEnumerable<Guid> ids)
        {
            var seen = new HashSet<Guid>();
            return ids.All(id => id != Guid.Empty && seen.Add(id));
        }
        static bool Valid(string value, int length) => !string.IsNullOrWhiteSpace(value) && value.Length <= length;
        static bool Utc(DateTime value) => value.Kind == DateTimeKind.Utc && value != default;
        static bool Tile(string text, string? color) =>
            Valid(text, Win.MaxDescriptionLength) && (color == null || WinPalette.GetHex(color) != null);

        if (Format != 1 || Stacks is null || Versions is null || Wins is null || RegularWins is null
            || Stacks.Contains(null!) || Versions.Contains(null!) || Wins.Contains(null!) || RegularWins.Contains(null!)
            || !Unique(Stacks.Select(s => s.Id)) || !Unique(Versions.Select(v => v.Id))
            || !Unique(Wins.Select(w => w.Id)) || !Unique(RegularWins.Select(w => w.Id))
            || Stacks.Count(s => !s.IsArchived && !s.Deleted) != 1)
            throw new InvalidDataException("Invalid archive header or identifiers.");

        var versions = Versions.ToDictionary(v => v.Id);
        var stacks = Stacks.Select(s => s.Id).ToHashSet();
        if (Stacks.Any(s => !Valid(s.Name, Stack.MaxNameLength) || !Enum.IsDefined(s.RollOverPeriod)
                || !Utc(s.CreatedAt) || !Utc(s.RollOverAnchor) || !TimeZoneInfo.TryFindSystemTimeZoneById(s.TimeZoneId, out _)
                || !versions.TryGetValue(s.ActiveStackVersionId, out var v) || v.StackId != s.Id)
            || Versions.Any(v => !stacks.Contains(v.StackId) || !Utc(v.CreatedAt))
            || Versions.GroupBy(v => v.StackId).Any(g => !g.Select(v => v.VersionNumber).Order().SequenceEqual(Enumerable.Range(1, g.Count())))
            || Wins.Any(w => !versions.ContainsKey(w.StackVersionId) || !Utc(w.CreatedAt) || w.StackVersion != null || !Tile(w.Description, w.Color))
            || RegularWins.Any(w => !Tile(w.Description, w.Color))
            || Stacks.Cast<BaseEntity>().Concat(Wins).Concat(RegularWins).Any(e => e.UpdatedAt is { } at && !Utc(at)))
            throw new InvalidDataException("Invalid archive data.");
    }

    public static Archive Merge(Archive left, Archive right)
    {
        left.Validate();
        right.Validate();
        static List<T> Latest<T>(IEnumerable<T> items, Func<T, Guid> id) where T : BaseEntity =>
            items.GroupBy(id).Select(group => group.OrderByDescending(x => x.UpdatedAt)
                .ThenByDescending(x => x.Deleted).ThenBy(x => JsonSerializer.Serialize(x), StringComparer.Ordinal).First()).ToList();

        // A freshly migrated peer has a newer seed timestamp but no selection by its owner.
        static bool Pristine(Archive data) => data.Stacks.Count == 1 && data.Wins.Count == 0
            && data.Versions.Count == 1 && data.Stacks[0].Id == StackService.DefaultStackId
            && data.Stacks[0].RollOverPeriod == RollOverPeriod.None
            && data.Stacks[0].UpdatedAt == data.Stacks[0].CreatedAt;
        var candidates = Pristine(left) && !Pristine(right) ? right.Stacks
            : Pristine(right) && !Pristine(left) ? left.Stacks
            : left.Stacks.Concat(right.Stacks);
        var stacks = Latest(candidates, s => s.Id);
        var current = stacks.Where(s => !s.Deleted).OrderBy(s => s.IsArchived)
            .ThenByDescending(s => s.UpdatedAt).ThenBy(s => s.Id).First();
        foreach (var stack in stacks) stack.IsArchived = stack != current;

        // Two devices may independently create the same numbered period.
        var versions = new List<StackVersion>();
        var aliases = new Dictionary<Guid, Guid>();
        foreach (var group in left.Versions.Concat(right.Versions).GroupBy(v => (v.StackId, v.VersionNumber)))
        {
            var chosen = group.OrderBy(v => v.Id).ThenBy(v => v.CreatedAt).First();
            versions.Add(chosen);
            foreach (var version in group) aliases[version.Id] = chosen.Id;
        }
        foreach (var stack in stacks) stack.ActiveStackVersionId = aliases[stack.ActiveStackVersionId];
        var wins = Latest(left.Wins.Concat(right.Wins), w => w.Id);
        foreach (var win in wins) win.StackVersionId = aliases[win.StackVersionId];
        var result = new Archive(1, stacks, versions, wins, Latest(left.RegularWins.Concat(right.RegularWins), w => w.Id));
        result.Validate();
        return result;
    }
}

public sealed class Transfer(IDbContextFactory<AppDbContext> factory)
{
    private static async Task<Archive> ReadAsync(AppDbContext db)
    {
        var data = new Archive(1, await db.Stacks.IgnoreQueryFilters(["Visible"]).AsNoTracking().ToListAsync(),
            await db.StackVersions.IgnoreQueryFilters(["Visible"]).AsNoTracking().ToListAsync(),
            await db.Wins.IgnoreQueryFilters(["Visible"]).AsNoTracking().ToListAsync(),
            await db.RegularWins.IgnoreQueryFilters(["Visible"]).AsNoTracking().ToListAsync());
        foreach (var stack in data.Stacks) stack.UserId = null;
        foreach (var win in data.RegularWins) win.UserId = null;
        return data;
    }

    public async Task<Archive> ExportAsync()
    {
        await using var db = factory.CreateDbContext();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var data = await ReadAsync(db);
        await tx.CommitAsync();
        return data;
    }

    private static async Task ReplaceAsync(AppDbContext db, Archive data)
    {
        data.Validate();
        var owner = db.OwnerId;
        foreach (var stack in data.Stacks) stack.UserId = owner;
        foreach (var win in data.RegularWins) win.UserId = owner;
        await db.Wins.IgnoreQueryFilters(["Visible"]).ExecuteDeleteAsync();
        await db.StackVersions.IgnoreQueryFilters(["Visible"]).ExecuteDeleteAsync();
        await db.Stacks.IgnoreQueryFilters(["Visible"]).ExecuteDeleteAsync();
        await db.RegularWins.IgnoreQueryFilters(["Visible"]).ExecuteDeleteAsync();
        db.Stacks.AddRange(data.Stacks);
        db.StackVersions.AddRange(data.Versions);
        db.Wins.AddRange(data.Wins);
        db.RegularWins.AddRange(data.RegularWins);
        await db.SaveChangesAsync();
    }

    public async Task RestoreAsync(Archive data)
    {
        await using var db = factory.CreateDbContext();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await ReplaceAsync(db, data);
        await tx.CommitAsync();
    }

    public async Task SyncAsync(AppDbContext remote)
    {
        await using var db = factory.CreateDbContext();
        await using var localTx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await using var remoteTx = await remote.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (db.OwnerId != null || await remote.Users.AnyAsync())
            throw new InvalidOperationException("Sync requires account-free databases.");
        var merged = Archive.Merge(await ReadAsync(db), await ReadAsync(remote));
        // EF fixes up navigation properties on attach. Keep each context’s object graph separate.
        var remoteCopy = JsonSerializer.Deserialize<Archive>(JsonSerializer.SerializeToUtf8Bytes(merged))!;
        await ReplaceAsync(remote, remoteCopy);
        await ReplaceAsync(db, merged);
        await remoteTx.CommitAsync();
        await localTx.CommitAsync();
    }

    public async Task<byte[]> SnapshotAsync()
    {
        await using var db = factory.CreateDbContext();
        if (db.OwnerId != null)
            throw new InvalidOperationException("Database downloads require account-free mode.");
        var source = (SqliteConnection)db.Database.GetDbConnection();
        var path = Path.GetTempFileName();
        try
        {
            await source.OpenAsync();
            using (var copy = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                copy.Open();
                source.BackupDatabase(copy);
            }
            return await File.ReadAllBytesAsync(path);
        }
        finally { File.Delete(path); }
    }
}
