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

    [Fact]
    public async Task CountsVisibleWinsPerStackAndReturnsOnlyTheNewestPreviewTiles()
    {
        await using var db = _factory.CreateDbContext();
        db.Stacks.AddRange(CreateStack(1, current: true), CreateStack(2), CreateStack(3));
        db.Wins.AddRange(Enumerable.Range(1, 25).Select(number => new Win
        {
            Id = Id(number),
            StackId = Id(1),
            Description = number <= 3 ? "Walk" : $"Win {number}",
            CreatedAt = Epoch.AddMinutes(number),
            Color = "Green",
        }));
        db.Wins.AddRange(Enumerable.Range(26, 5).Select(number => new Win
        {
            Id = Id(number),
            StackId = Id(1),
            Description = "Deleted repeat",
            CreatedAt = Epoch.AddMinutes(number),
            Deleted = true,
        }));
        db.Wins.Add(new Win { Id = Id(31), StackId = Id(2), Description = "Read", CreatedAt = Epoch });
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
            Name = $"Stack {number}",
            CreatedAt = Epoch.AddDays(day),
            IsArchived = !current,
            Deleted = deleted,
        };

    private static Guid Id(int number) => new(number, 1, 0, new byte[8]);

    private sealed class TestFactory(string databasePath) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False").Options);
    }
}
