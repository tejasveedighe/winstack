using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Models;
using WinStack.Services;

namespace WinStack.Tests;

public sealed class StackServiceTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"winstack-stacks-{Guid.NewGuid():N}");
    private static readonly DateTime Epoch = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private TestFactory _factory = null!;
    private StackService _service = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        _factory = new TestFactory(Path.Combine(_directory, "stacks.db"));
        _service = new StackService(_factory, TimeProvider.System);
        await using var db = _factory.CreateDbContext();
        await db.Database.MigrateAsync();
        await db.Stacks.ExecuteUpdateAsync(update => update.SetProperty(stack => stack.Deleted, true));
    }

    public Task DisposeAsync()
    {
        Directory.Delete(_directory, recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task SelectingAnOlderVersionRedirectsWinsAndKeepsRolloverNumbering()
    {
        var clock = new TestClock { Now = Epoch };
        var service = new StackService(_factory, clock);
        var wins = new WinService(_factory, clock);
        var other = await service.CreateAsync("Other");
        var stack = await service.CreateAsync("Reading", RollOverPeriod.Daily);
        var second = await service.AddVersionAsync(stack.Id);
        await wins.CreateAsync("Second");

        Assert.False(await service.SetCurrentVersionAsync(stack.Id, other.ActiveStackVersionId));
        Assert.Equal(second.Id, (await service.ReadCurrentAsync()).ActiveStackVersionId);
        Assert.True(await service.SetCurrentVersionAsync(stack.Id, stack.ActiveStackVersionId));
        Assert.Equal(1, (await service.GetVersionsWindowAsync(stack.Id))!.SelectedNumber);
        Assert.Equal(stack.ActiveStackVersionId, (await wins.CreateAsync("First")).StackVersionId);
        Assert.Equal("Second", Assert.Single((await wins.ReadAsync(1, second.Id)).Wins).Description);
        Assert.Equal("First", (await service.GetStackWindowAsync(0)).Stacks.Single(s => s.IsCurrent).MostRepeatedWinDescription);

        clock.Now = Epoch.AddDays(1);
        await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        Assert.Equal(3, (await service.GetVersionsWindowAsync(stack.Id))!.SelectedNumber);
    }

    [Fact]
    public async Task TwoMissedDaysAndManualVersionsKeepEachStacksWinsSeparate()
    {
        var clock = new TestClock { Now = Epoch.AddHours(12) };
        var service = new StackService(_factory, clock);
        var wins = new WinService(_factory, clock);
        var daily = await service.CreateAsync("Reading", RollOverPeriod.Daily);
        var original = await wins.CreateAsync("Book");
        var other = await service.CreateAsync("Other");

        clock.Now = clock.Now.AddDays(2);
        await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        var history = (await service.GetVersionsWindowAsync(daily.Id))!;
        Assert.Equal("Reading", history.Root.Name);
        Assert.Equal(3, history.SelectedNumber);
        Assert.Equal(new[] { Epoch.AddHours(12), Epoch.AddDays(1), Epoch.AddDays(2) },
            history.Versions.Select(v => v.CreatedAt));
        Assert.Equal(original.Id, Assert.Single((await wins.ReadAsync(1, history.Versions[0].Id)).Wins).Id);
        Assert.Equal(0, (await wins.ReadAsync(1, history.Versions[1].Id)).Total);
        Assert.Equal(other.Id, (await service.ReadCurrentAsync()).Id);

        await service.SetCurrentAsync(daily.Id);
        var manual = await service.AddVersionAsync(daily.Id);
        Assert.Equal(4, manual.VersionNumber);
        Assert.Equal(manual.Id, (await service.ReadCurrentAsync()).ActiveStackVersionId);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            wins.CreateAsync("Stale", stackVersionId: history.Root.ActiveStackVersionId));
        Assert.Equal(manual.Id, (await wins.CreateAsync("Chapter")).StackVersionId);
        clock.Now = clock.Now.AddDays(1);
        await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        Assert.Equal(5, (await service.GetVersionsWindowAsync(daily.Id))!.Total);
        Assert.Equal(0, (await wins.ReadAsync(1)).Total);
    }

    [Fact]
    public async Task MigrationRetainsParentNameCurrentScheduleAndHistoricalWins()
    {
        await using var db = _factory.CreateDbContext();
        await db.Database.MigrateAsync("20261211050627_AddStackVersionLineage");
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE Stacks SET Deleted = 0, IsArchived = 1;
            INSERT INTO Stacks (Id, Name, CreatedAt, IsArchived, RollOverPeriod, Deleted, VersionRootId, VersionNumber)
            SELECT '00000000-0000-0000-0000-000000000002', '2026-01-02', '2026-01-02', 0, 1, 0, Id, 2 FROM Stacks;
            INSERT INTO Wins (Id, Description, CreatedAt, Deleted, StackId)
            SELECT Id, Name, CreatedAt, 0, Id FROM Stacks;
            """);
        await db.Database.MigrateAsync();
        var current = await _service.ReadCurrentAsync();
        Assert.Equal("My wins", current.Name);
        Assert.Equal(RollOverPeriod.Daily, current.RollOverPeriod);
        Assert.Equal(1, await _service.GetStackCountAsync());
        var wins = new WinService(_factory, TimeProvider.System);
        Assert.Equal("2026-01-02", Assert.Single((await wins.ReadAsync(1, current.ActiveStackVersionId)).Wins).Description);
        Assert.Equal("My wins", Assert.Single((await wins.ReadAsync(1, current.Id)).Wins).Description);
    }

    [Fact]
    public async Task OrdersByCreationThenIdAndExcludesDeletedStacks()
    {
        await using var db = _factory.CreateDbContext();
        db.Stacks.AddRange(
            CreateStack(3, day: 1, current: true),
            CreateStack(1, day: 2),
            CreateStack(2, day: 1),
            CreateStack(4, day: 0, deleted: true),
            CreateStack(5, day: 1, deleted: true)
        );
        await db.SaveChangesAsync();

        Assert.Equal(3, await _service.GetStackCountAsync());
        Assert.Equal(1, await _service.GetCurrentStackIndexAsync());
        var window = await _service.GetStackWindowAsync(1);
        Assert.Equal(0, window.StartIndex);
        Assert.Equal(new[] { Id(2), Id(3), Id(1) }, window.Stacks.Select(stack => stack.Id));
        Assert.Equal(Id(3), Assert.Single(window.Stacks, stack => stack.IsCurrent).Id);

        Assert.True(await _service.SetCurrentAsync(Id(1)));
        Assert.Equal(2, await _service.GetCurrentStackIndexAsync());
    }

    [Theory]
    [InlineData(1_025, 0, 0, 50)]
    [InlineData(1_025, 500, 475, 50)]
    [InlineData(1_025, 1_024, 975, 50)]
    [InlineData(15, 14, 0, 15)]
    public async Task ClampsWindowAndKeepsAbsoluteIndices(int total, int selected, int start, int size)
    {
        await using var db = _factory.CreateDbContext();
        db.Stacks.AddRange(Enumerable.Range(1, total).Select(number => CreateStack(number, day: number)));
        await db.SaveChangesAsync();

        var window = await _service.GetStackWindowAsync(selected);

        Assert.Equal(start, window.StartIndex);
        Assert.Equal(size, window.Stacks.Count);
        Assert.Equal(Enumerable.Range(start + 1, size).Select(Id), window.Stacks.Select(stack => stack.Id));
    }

    [Fact]
    public async Task ReturnsAnEmptyWindowWhenAllStacksAreDeleted()
    {
        Assert.Equal(0, await _service.GetStackCountAsync());
        Assert.Null(await _service.GetCurrentStackIndexAsync());
        var window = await _service.GetStackWindowAsync(0);
        Assert.Equal(0, window.StartIndex);
        Assert.Empty(window.Stacks);
    }

    [Theory]
    [InlineData(RollOverPeriod.Daily, 2026, 1, 2)]
    [InlineData(RollOverPeriod.Weekly, 2026, 1, 5)]
    [InlineData(RollOverPeriod.Monthly, 2028, 3, 1)]
    [InlineData(RollOverPeriod.Monthly, 2027, 1, 1)]
    public async Task RollsOverAtLocalMidnight(
        RollOverPeriod period, int year, int month, int day)
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test zone", TimeSpan.FromMinutes(330), "Test zone", "Test zone");
        var boundary = new DateTimeOffset(year, month, day, 0, 0, 0, zone.BaseUtcOffset);
        var clock = new TestClock { Now = boundary.AddDays(-1) };
        var service = new StackService(_factory, clock);
        var original = await service.CreateAsync("Original");
        await new WinService(_factory, clock).CreateAsync("Keep this win");
        Assert.True(await service.SetRollOverPeriodAsync(original.Id, period));

        clock.Now = boundary.AddSeconds(-1);
        await service.ApplyRollOverAsync(zone);
        Assert.Equal(original.Id, (await service.ReadCurrentAsync()).Id);

        clock.Now = boundary;
        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => service.ApplyRollOverAsync(zone))));
        await service.ApplyRollOverAsync(zone);
        var current = await service.ReadCurrentAsync();
        Assert.Equal(original.Id, current.Id);
        Assert.Equal(original.Name, current.Name);
        Assert.Equal(period, current.RollOverPeriod);
        var versions = (await service.GetVersionsWindowAsync(current.Id))!;
        Assert.Equal(2, versions.Total);
        Assert.Equal(boundary.UtcDateTime, versions.Versions.Last().CreatedAt);
        var summary = Assert.Single((await service.GetStackWindowAsync(0)).Stacks);
        Assert.True(summary.IsCurrent);
        Assert.Equal(0, summary.WinCount);
        Assert.Equal(1, (await new WinService(_factory, clock).ReadAsync(1, original.ActiveStackVersionId)).Total);
    }

    [Fact]
    public async Task KeepsEmptyRolloverVersionsInABoundedWindowWithStableNumbers()
    {
        var clock = new TestClock { Now = Epoch };
        var service = new StackService(_factory, clock);
        var root = await service.CreateAsync("Daily wins", RollOverPeriod.Daily);
        var wins = new WinService(_factory, clock);
        var win = await wins.CreateAsync("First day");

        for (var day = 1; day < 65; day++)
        {
            clock.Now = Epoch.AddDays(day);
            await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        }

        var current = await service.ReadCurrentAsync();
        var latest = (await service.GetVersionsWindowAsync(current.Id))!;
        Assert.Equal(root.Id, latest.Root.Id);
        Assert.Equal(65, latest.Total);
        Assert.Equal(65, latest.SelectedNumber);
        Assert.Equal(Enumerable.Range(16, 50), latest.Versions.Select(version => version.VersionNumber));
        Assert.Equal(current.ActiveStackVersionId, latest.Versions.Last().Id);

        var early = (await service.GetVersionsWindowAsync(root.Id, 1))!;
        Assert.Equal(Enumerable.Range(1, 50), early.Versions.Select(version => version.VersionNumber));
        Assert.Equal(0, (await wins.ReadAsync(30, early.Versions[1].Id)).Total);
        Assert.True(await wins.EditAsync(win.Id, "Edited after rollover"));
        Assert.Equal("Edited after rollover", Assert.Single((await wins.ReadAsync(30, root.Id)).Wins).Description);
    }

    [Fact]
    public async Task AChangedScheduleStartsInTheCurrentPeriodAndCatchesUpAfterwards()
    {
        var clock = new TestClock { Now = Epoch };
        var service = new StackService(_factory, clock);
        var original = await service.CreateAsync("Original");

        clock.Now = Epoch.AddDays(10);
        await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        Assert.Equal(original.Id, (await service.ReadCurrentAsync()).Id);
        await service.SetRollOverPeriodAsync(original.Id, RollOverPeriod.Daily);
        await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        Assert.Equal(original.Id, (await service.ReadCurrentAsync()).Id);

        clock.Now = Epoch.AddMonths(1);
        await service.SetRollOverPeriodAsync(original.Id, RollOverPeriod.Daily);
        await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        var current = await service.ReadCurrentAsync();
        Assert.Equal("Original", current.Name);
        Assert.Equal(22, (await service.GetVersionsWindowAsync(current.Id))!.Total);
        Assert.Equal(1, await service.GetStackCountAsync());

        Assert.True(await service.SetRollOverPeriodAsync(current.Id, RollOverPeriod.None));
        clock.Now = Epoch.AddMonths(2);
        await service.ApplyRollOverAsync(TimeZoneInfo.Utc);
        Assert.Equal(current.Id, (await service.ReadCurrentAsync()).Id);
    }

    [Fact]
    public async Task CountsVisibleWinsPerStackAndReturnsOnlyTheNewestPreviewTiles()
    {
        await using var db = _factory.CreateDbContext();
        db.Stacks.AddRange(CreateStack(1, current: true), CreateStack(2), CreateStack(3));
        foreach (var stack in db.Stacks.Local.ToList())
            db.StackVersions.Add(new StackVersion { Id = stack.Id, StackId = stack.Id, VersionNumber = 1 });

        db.Wins.AddRange(Enumerable.Range(1, 25).Select(number => new Win
        {
            Id = Id(number),
            StackVersionId = Id(1),
            Description = number <= 3 ? "Walk" : $"Win {number}",
            CreatedAt = Epoch.AddMinutes(number),
            Color = "Green",
        }));
        db.Wins.AddRange(Enumerable.Range(26, 5).Select(number => new Win
        {
            Id = Id(number),
            StackVersionId = Id(1),
            Description = "Deleted repeat",
            CreatedAt = Epoch.AddMinutes(number),
            Deleted = true,
        }));
        db.Wins.Add(new Win { Id = Id(31), StackVersionId = Id(2), Description = "Read", CreatedAt = Epoch });
        await db.SaveChangesAsync();

        var window = await _service.GetStackWindowAsync(0);
        var first = window.Stacks[0];
        Assert.Equal(25, first.WinCount);
        Assert.Equal("Walk", first.MostRepeatedWinDescription);
        Assert.Equal(3, first.MostRepeatedWinCount);
        Assert.Equal(Enumerable.Range(6, 20).Reverse().Select(Id), first.PreviewTiles.Select(tile => tile.Id));
        Assert.Equal("Green", first.PreviewTiles[0].Color);
        Assert.Equal(DateTimeKind.Utc, first.PreviewTiles[0].CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, first.CreatedAt.Kind);

        var second = window.Stacks[1];
        Assert.Equal(1, second.WinCount);
        Assert.Equal("Read", second.MostRepeatedWinDescription);
        Assert.Equal(1, second.MostRepeatedWinCount);

        var empty = window.Stacks[2];
        Assert.Equal(0, empty.WinCount);
        Assert.Null(empty.MostRepeatedWinDescription);
        Assert.Equal(0, empty.MostRepeatedWinCount);
        Assert.Empty(empty.PreviewTiles);
    }

    private static Stack CreateStack(int number, int day = 0, bool current = false, bool deleted = false) =>
        new()
        {
            Id = Id(number),
            ActiveStackVersionId = Id(number),
            Name = $"Stack {number}",
            CreatedAt = Epoch.AddDays(day),
            IsArchived = !current,
            Deleted = deleted,
        };

    private static Guid Id(int number) => new(number, 1, 0, new byte[8]);

    [Fact]
    public async Task SavingAcrossLocalMidnightCatchesUpWithoutBrowser()
    {
        var clock = new TestClock { Now = new DateTimeOffset(Epoch) };
        var service = new StackService(_factory, clock);
        var stack = await service.CreateAsync("Daily");
        await service.SetRollOverPeriodAsync(stack.Id, RollOverPeriod.Daily, "Asia/Kolkata");
        clock.Now = clock.Now.AddHours(43);
        var win = await new WinService(_factory, clock).CreateAsync("New day", stackId: stack.Id);
        var history = (await service.GetVersionsWindowAsync(stack.Id))!;
        Assert.Equal(3, history.Total);
        Assert.Equal(history.Versions.Last().Id, win.StackVersionId);
        Assert.Equal(Epoch.AddHours(42.5), history.Versions.Last().CreatedAt);
    }

    [Fact]
    public async Task StatisticsSpanVersionsButExcludeDeletedWins()
    {
        var first = await _service.CreateAsync("One");
        var wins = new WinService(_factory, TimeProvider.System);
        await wins.CreateAsync("Read");
        await _service.AddVersionAsync(first.Id);
        await wins.CreateAsync("Read");
        await wins.DeleteAsync((await wins.CreateAsync("Remove")).Id);
        await _service.CreateAsync("Two");
        await wins.CreateAsync("Run");
        var stats = new Statistics(_factory);
        var report = await stats.ReadAsync(first.Id, TimeZoneInfo.Utc);
        Assert.Equal(2, report.Top["Read"]);
        Assert.Equal(2, report.Daily.Values.Sum());
        Assert.Equal(3, (await stats.ReadAsync(null, TimeZoneInfo.Utc)).Hourly.Sum());
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TestFactory(string databasePath) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False").Options);
    }
}
