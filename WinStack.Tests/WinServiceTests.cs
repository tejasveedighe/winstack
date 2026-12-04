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
        Assert.Null(stored.UpdatedAt);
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

        Assert.True(await _service.DeleteAsync(next.Id));
        Assert.False(await _service.DeleteAsync(next.Id));
        var window = await _service.ReadAsync(WinService.PageSize);
        Assert.Equal(1, window.Total);
        Assert.Equal(first.Id, Assert.Single(window.Wins).Id);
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
        var second = await _service.ReadOlderAsync(first.Wins[^1]);
        var third = await _service.ReadOlderAsync(second[^1]);

        Assert.Equal(ids.Count, first.Total);
        Assert.Equal(WinService.PageSize, first.Wins.Count);
        Assert.Equal(WinService.PageSize, second.Count);
        Assert.Equal(5, third.Count);
        Assert.Equal(ids.OrderDescending(), first.Wins.Concat(second).Concat(third).Select(win => win.Id));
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
