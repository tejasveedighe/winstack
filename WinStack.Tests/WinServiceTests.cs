using Microsoft.EntityFrameworkCore;
using WinStack.Data;
using WinStack.Models;
using WinStack.Services;

namespace WinStack.Tests;

public sealed class WinServiceTests : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"winstack-{Guid.NewGuid():N}");
    private readonly TestClock _clock = new();
    private TestFactory _factory = null!;
    private WinService _service = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        _factory = new TestFactory(DatabasePath);
        _service = new WinService(_factory, _clock);

        await using var db = _factory.CreateDbContext();
        await db.Database.MigrateAsync();
    }

    private string DatabasePath => Path.Combine(_directory, "wins.db");

    public Task DisposeAsync()
    {
        Directory.Delete(_directory, recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task StacksMigrationAssignsExistingWinsIncludingDeletedRows()
    {
        var factory = new TestFactory(Path.Combine(_directory, "upgrade.db"));
        await using var db = factory.CreateDbContext();
        await db.Database.MigrateAsync("20261209053126_AddRegularWinUpdatedAt");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Wins (Id, Description, CreatedAt, Deleted)
            VALUES ('00000000-0000-0000-0000-000000000001', 'Existing win', '2026-01-01', 0),
                   ('00000000-0000-0000-0000-000000000002', 'Deleted win', '2026-01-02', 1);
            """);

        await db.Database.MigrateAsync();

        var current = await new StackService(factory, _clock).ReadCurrentAsync();
        var window = await new WinService(factory, _clock).ReadAsync(1);
        Assert.Equal("Existing win", Assert.Single(window.Wins).Description);
        var stored = await db.Wins.IgnoreQueryFilters().ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, win => Assert.Equal(current.Id, win.StackVersionId));
    }

    [Fact]
    public async Task StartingStackArchivesPreviousStackAndScopesWinsAndPagination()
    {
        var stacks = new StackService(_factory, _clock);
        var previous = await stacks.ReadCurrentAsync();
        var original = await _service.CreateAsync("Original win");
        var template = await _service.CreateRegularWinAsync("Preset win");

        var current = await stacks.CreateAsync("  New stack  ");
        Assert.Equal("New stack", current.Name);
        Assert.Equal(current.Id, (await stacks.ReadCurrentAsync()).Id);
        Assert.Equal(0, (await _service.ReadAsync(1)).Total);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.CreateAsync("Stale tab", stackVersionId: previous.Id));

        var added = await _service.CreateAsync("New win", stackVersionId: current.Id);
        var presetWin = Assert.IsType<Win>(await _service.LogRegularWinAsync(template.Id));
        Assert.Equal(current.Id, added.StackVersionId);
        Assert.Equal(current.Id, presetWin.StackVersionId);
        Assert.Equal(2, (await _service.ReadAsync(1)).Total);
        var currentWins = await _service.ReadAsync(2);
        Assert.Empty(await _service.ReadOlderAsync(currentWins.Wins[^1]));
        Assert.Equal(original.Id, Assert.Single((await _service.ReadAsync(1, previous.Id)).Wins).Id);

        await using var db = _factory.CreateDbContext();
        var archived = await db.Stacks.SingleAsync(stack => stack.ActiveStackVersionId == previous.Id);
        Assert.True(archived.IsArchived);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, archived.UpdatedAt);
    }

    [Fact]
    public async Task BrowsingAndReactivatingAStackPreservesItsWins()
    {
        var stacks = new StackService(_factory, _clock);
        var original = await stacks.ReadCurrentAsync();
        await _service.CreateAsync("Walk", "Green");
        _clock.Advance();
        await _service.CreateAsync("Walk", "Blue");
        var removed = await _service.CreateAsync("Swim", "Red");
        var newer = await stacks.CreateAsync("Another stack");
        _clock.Advance();
        await _service.DeleteAsync(removed.Id);

        var library = (await stacks.GetStackWindowAsync(0)).Stacks;
        Assert.Equal(2, library.Count);
        Assert.Equal(newer.Id, Assert.Single(library, stack => stack.IsCurrent).Id);
        var preview = Assert.Single(library, stack => stack.Id == original.Id);
        Assert.Equal(new[] { "Blue", "Green" }, preview.PreviewTiles.Select(tile => tile.Color));
        Assert.Equal("Walk", preview.MostRepeatedWinDescription);
        Assert.Equal(2, preview.MostRepeatedWinCount);
        Assert.False(await stacks.SetCurrentAsync(Guid.Empty));
        Assert.Equal(newer.Id, (await stacks.ReadCurrentAsync()).Id);

        Assert.True(await stacks.SetCurrentAsync(original.Id));
        var reopened = new StackService(_factory, _clock);
        Assert.Equal(original.Id, (await reopened.ReadCurrentAsync()).Id);
        Assert.Equal(2, (await _service.ReadAsync(10)).Total);
        Assert.Equal(original.Id, (await _service.CreateAsync("Read")).StackVersionId);
    }

    [Fact]
    public async Task FirstWinIsTrimmedCountedAndStoredInUtc()
    {
        var empty = await _service.ReadAsync(WinService.PageSize);
        Assert.Equal(0, empty.Total);
        Assert.Empty(empty.Wins);

        var created = await _service.CreateAsync("  Read the newspaper  ");
        var window = await _service.ReadAsync(WinService.PageSize);
        var stored = Assert.Single(window.Wins);

        Assert.Equal(1, window.Total);
        Assert.Equal(created.Id, stored.Id);
        Assert.NotEqual(Guid.Empty, stored.Id);
        Assert.Equal("Read the newspaper", stored.Description);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, stored.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, stored.CreatedAt.Kind);
        Assert.Equal(stored.CreatedAt, stored.UpdatedAt);
        Assert.Equal(DateTimeKind.Utc, stored.UpdatedAt!.Value.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\n ")]
    public async Task RejectsBlankDescriptions(string description)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateAsync(description));
        Assert.Equal(0, (await _service.ReadAsync(1)).Total);
    }

    [Fact]
    public async Task EnforcesDescriptionLengthAndPreservesEntryAfterInvalidEdit()
    {
        var maximum = new string('x', Win.MaxDescriptionLength);
        var win = await _service.CreateAsync(maximum);
        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateAsync(maximum + "x"));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.EditAsync(win.Id, "   "));
        Assert.Equal(maximum, Assert.Single((await _service.ReadAsync(1)).Wins).Description);
    }

    [Fact]
    public async Task StacksNewestFirstAndAllowsIntentionalRepeats()
    {
        var first = await _service.CreateAsync("Went for a walk");
        _clock.Advance();
        var next = await _service.CreateAsync("Went for a walk");
        var window = await _service.ReadAsync(WinService.PageSize);

        Assert.Equal(2, window.Total);
        Assert.Equal(new[] { next.Id, first.Id }, window.Wins.Select(win => win.Id));
    }

    [Theory]
    [InlineData("Morning walk", "WALK,   morning!", true)]
    [InlineData("Morning walk", "Morning walks", false)]
    [InlineData("Morning walk", "Long morning walk", true)]
    [InlineData("Run 5 km", "Run 15 km", false)]
    [InlineData("Go go", "Go", true)]
    [InlineData("☀️", "❤️", false)]
    public async Task MakeDefaultMatchesWholeWordsRegardlessOfColor(string saved, string candidate, bool matches)
    {
        var preset = await _service.CreateRegularWinAsync(saved, "Blue");
        var win = await _service.CreateAsync(candidate, "Red");
        var found = WinService.FindMatchingPresets(await _service.ReadRegularWinsAsync(), win.Description);
        Assert.Equal(matches ? preset.Id : (Guid?)null, found.SingleOrDefault()?.Id);

        await _service.DeleteRegularWinAsync(preset.Id);
        Assert.Empty(WinService.FindMatchingPresets(await _service.ReadRegularWinsAsync(), win.Description));
    }

    [Fact]
    public async Task MakeDefaultListsAllExactAndSimilarPresets()
    {
        await _service.CreateRegularWinAsync("Morning walk");
        await _service.CreateRegularWinAsync("Long morning walk");
        await _service.CreateRegularWinAsync("Morning walk", "Blue");
        await _service.CreateRegularWinAsync("Morning coffee");

        var matches = WinService.FindMatchingPresets(await _service.ReadRegularWinsAsync(), "Morning walk");
        Assert.Equal(3, matches.Count);
        Assert.DoesNotContain(matches, preset => preset.Description == "Morning coffee");
    }

    [Fact]
    public async Task RegularWinCanBeLoggedRepeatedlyAndRemovedWithoutChangingHistory()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateRegularWinAsync("  "));
        await _service.CreateRegularWinAsync("  Woke up at 7 am  ");
        Assert.Equal(0, (await _service.ReadAsync(1)).Total);

        var reopened = new WinService(new TestFactory(DatabasePath), _clock);
        var template = Assert.Single(await reopened.ReadRegularWinsAsync());
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, template.UpdatedAt);
        Assert.Equal(DateTimeKind.Utc, template.UpdatedAt!.Value.Kind);
        var first = Assert.IsType<Win>(await reopened.LogRegularWinAsync(template.Id));
        _clock.Advance();
        var second = Assert.IsType<Win>(await reopened.LogRegularWinAsync(template.Id));
        Assert.Equal(second.CreatedAt, second.UpdatedAt);
        Assert.Equal(template.UpdatedAt, Assert.Single(await reopened.ReadRegularWinsAsync()).UpdatedAt);

        _clock.Advance();
        var deletedAt = _clock.GetUtcNow().UtcDateTime;
        await reopened.DeleteRegularWinAsync(template.Id);
        _clock.Advance();
        await reopened.DeleteRegularWinAsync(template.Id);
        Assert.Empty(await _service.ReadRegularWinsAsync());
        Assert.Null(await _service.LogRegularWinAsync(template.Id));
        Assert.False(await _service.SetRegularWinColorAsync(template.Id, "Blue"));

        await using var db = _factory.CreateDbContext();
        var deleted = await db.RegularWins.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(template.Id, deleted.Id);
        Assert.True(deleted.Deleted);
        Assert.Equal(deletedAt, deleted.UpdatedAt);
        Assert.Null(deleted.Color);

        var history = await _service.ReadAsync(2);
        Assert.Equal(2, history.Total);
        Assert.Equal(new[] { second.Id, first.Id }, history.Wins.Select(win => win.Id));
        Assert.All(history.Wins, win => Assert.Equal("Woke up at 7 am", win.Description));
    }

    [Fact]
    public async Task NewRegularWinsInheritTheCurrentTemplateColor()
    {
        var template = await _service.CreateRegularWinAsync("Went for a walk", "Blue");
        var uncoloredTemplate = await _service.CreateRegularWinAsync("Read a book");
        var reopened = new WinService(new TestFactory(DatabasePath), _clock);

        var first = Assert.IsType<Win>(await reopened.LogRegularWinAsync(template.Id));
        Assert.Equal("Blue", first.Color);
        Assert.Null(Assert.IsType<Win>(await reopened.LogRegularWinAsync(uncoloredTemplate.Id)).Color);

        await Assert.ThrowsAsync<ArgumentException>(() => reopened.SetRegularWinColorAsync(template.Id, "unknown"));
        _clock.Advance();
        Assert.True(await reopened.SetRegularWinColorAsync(template.Id, "Pink"));
        Assert.Equal(
            _clock.GetUtcNow().UtcDateTime,
            (await reopened.ReadRegularWinsAsync()).Single(win => win.Id == template.Id).UpdatedAt
        );
        Assert.Equal("Pink", Assert.IsType<Win>(await _service.LogRegularWinAsync(template.Id)).Color);

        Assert.True(await reopened.SetRegularWinColorAsync(template.Id, null));
        Assert.Null(Assert.IsType<Win>(await _service.LogRegularWinAsync(template.Id)).Color);
        Assert.Equal("Blue", (await _service.ReadAsync(4)).Wins.Single(win => win.Id == first.Id).Color);
    }

    [Fact]
    public async Task CreatingAWinPersistsCustomColorWithTheDescription()
    {
        var win = await _service.CreateAsync("  Read a book  ", "#123aBC");

        var window = await _service.ReadAsync(WinService.PageSize);
        var saved = Assert.Single(window.Wins);
        Assert.Equal(win.Id, saved.Id);
        Assert.Equal("Read a book", saved.Description);
        Assert.Equal("#123aBC", saved.Color);
        Assert.Equal("#123abc", WinPalette.GetHex(saved.Color));
        _clock.Advance();
        Assert.True(await _service.SetColorAsync(win.Id, "#ffffff"));
        var recolored = Assert.Single((await _service.ReadAsync(1)).Wins);
        Assert.Equal("#ffffff", recolored.Color);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, recolored.UpdatedAt);
    }

    [Theory]
    [InlineData("#12345")]
    [InlineData("#12345678")]
    [InlineData("#12345z")]
    [InlineData("red")]
    [InlineData("")]
    public async Task InvalidCustomColorsDoNotCreateAWin(string color)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateAsync("Read a book", color));
        Assert.Empty((await _service.ReadAsync(1)).Wins);
    }

    [Fact]
    public async Task ColorsCanBeSavedEditedAndClearedPerWin()
    {
        var win = await _service.CreateAsync("Went for a walk");
        var other = await _service.CreateAsync("Read a book");

        await Assert.ThrowsAsync<ArgumentException>(() => _service.SetColorAsync(win.Id, "unknown"));
        Assert.True(await _service.SetColorAsync(win.Id, "Blue"));
        Assert.True(await _service.SetColorAsync(other.Id, "Pink"));
        Assert.True(await _service.EditAsync(win.Id, "Walked in the park"));

        var reopened = new WinService(new TestFactory(DatabasePath), _clock);
        var history = await reopened.ReadAsync(2);
        Assert.Equal("Blue", history.Wins.Single(item => item.Id == win.Id).Color);
        Assert.Equal("Pink", history.Wins.Single(item => item.Id == other.Id).Color);

        Assert.True(await reopened.SetColorAsync(win.Id, null));
        Assert.Null((await _service.ReadAsync(2)).Wins.Single(item => item.Id == win.Id).Color);
    }

    [Fact]
    public async Task EditingKeepsTheOriginalPositionAndDeletionUpdatesTheCount()
    {
        var first = await _service.CreateAsync("Read a book");
        _clock.Advance();
        var next = await _service.CreateAsync("Cleaned my room");
        _clock.Advance();

        Assert.True(await _service.EditAsync(first.Id, " Finished a chapter "));
        var wins = (await _service.ReadAsync(WinService.PageSize)).Wins;
        Assert.Equal(new[] { next.Id, first.Id }, wins.Select(win => win.Id));
        Assert.Equal("Finished a chapter", wins[1].Description);
        Assert.Equal(first.CreatedAt, wins[1].CreatedAt);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, wins[1].UpdatedAt!.Value);
        Assert.Equal(DateTimeKind.Utc, wins[1].UpdatedAt!.Value.Kind);

        var deletedAt = _clock.GetUtcNow().UtcDateTime;
        Assert.True(await _service.DeleteAsync(next.Id));
        _clock.Advance();
        Assert.False(await _service.DeleteAsync(next.Id));
        Assert.False(await _service.EditAsync(next.Id, "Changed after deletion"));
        Assert.False(await _service.SetColorAsync(next.Id, "Blue"));
        var window = await _service.ReadAsync(WinService.PageSize);
        Assert.Equal(1, window.Total);
        Assert.Equal(first.Id, Assert.Single(window.Wins).Id);

        await using var db = _factory.CreateDbContext();
        var deleted = await db.Wins.IgnoreQueryFilters().SingleAsync(win => win.Id == next.Id);
        Assert.True(deleted.Deleted);
        Assert.Equal(deletedAt, deleted.UpdatedAt);
        Assert.Equal(next.Description, deleted.Description);
        Assert.Null(deleted.Color);
    }

    [Fact]
    public async Task ReopeningTheDatabasePreservesTheStack()
    {
        var created = await _service.CreateAsync("Completed a workout");

        var reopened = new TestFactory(DatabasePath);
        await using (var db = reopened.CreateDbContext())
            await db.Database.MigrateAsync();

        var window = await new WinService(reopened, _clock).ReadAsync(WinService.PageSize);
        Assert.Equal(1, window.Total);
        Assert.Equal(created.Id, Assert.Single(window.Wins).Id);
    }

    [Fact]
    public async Task LoadsOlderWinsAcrossTimestampTiesWithoutGapsOrDuplicates()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 2 * WinService.PageSize + 5; i++)
            ids.Add((await _service.CreateAsync($"Win {i}")).Id);

        var first = await _service.ReadAsync(WinService.PageSize);
        var deletedId = ids.OrderDescending().ElementAt(WinService.PageSize);
        Assert.True(await _service.DeleteAsync(deletedId));
        var second = await _service.ReadOlderAsync(first.Wins[^1]);
        var third = await _service.ReadOlderAsync(second[^1]);

        Assert.Equal(ids.Count - 1, (await _service.ReadAsync(1)).Total);
        Assert.Equal(WinService.PageSize, first.Wins.Count);
        Assert.Equal(WinService.PageSize, second.Count);
        Assert.Equal(4, third.Count);
        Assert.Equal(
            ids.Where(id => id != deletedId).OrderDescending(),
            first.Wins.Concat(second).Concat(third).Select(win => win.Id)
        );
        Assert.Empty(await _service.ReadOlderAsync(third[^1]));
    }

    private sealed class TestFactory(string databasePath) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False").Options);
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 4, 8, 30, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance() => _now = _now.AddMinutes(1);
    }
}
