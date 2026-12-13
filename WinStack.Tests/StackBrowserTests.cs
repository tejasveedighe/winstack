using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinStack.Components.Shared;
using WinStack.Data;
using WinStack.Models;
using WinStack.Services;

namespace WinStack.Tests;

public sealed class StackBrowserTests : IAsyncLifetime
{
    private const string SelectedDot = ".dot[aria-current=true]";
    private const string Card = ".card-content";
    private const string UseButton = Card + " button";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"winstack-browser-{Guid.NewGuid():N}");
    private readonly BunitContext _context = new();
    private BunitJSModuleInterop _connection = null!;
    private SqliteFactory _factory = null!;
    private StackService _stacks = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_directory);
        _factory = new SqliteFactory(Path.Combine(_directory, "stacks.db"));
        _stacks = new StackService(_factory, TimeProvider.System);
        _context.Services.AddSingleton(_stacks);
        _context.Renderer.SetRendererInfo(new RendererInfo("Server", true));
        var module = _context.JSInterop.SetupModule("./js/stack-browser.js");
        _connection = module.SetupModule("connect", _ => true);
        _connection.SetupVoid("reveal", _ => true).SetVoidResult();
        _connection.SetupVoid("focusSelectedDot").SetVoidResult();
        _connection.SetupVoid("dispose").SetVoidResult();
        var observer = module.SetupModule("observePager", _ => true);
        observer.SetupVoid("dispose").SetVoidResult();
        await using var db = _factory.CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task StartsOnTheCurrentStackAndUsesANeighborWithoutNavigation()
    {
        _connection.SetupVoid("slide", _ => true).SetVoidResult();
        var older = (await _stacks.ReadCurrentAsync()).Id;
        var wins = new WinService(_factory, TimeProvider.System);
        await wins.CreateAsync("Walk", "Green");
        await wins.CreateAsync("Walk", "Blue");
        await _stacks.CreateAsync("New stack");

        var view = _context.Render<StackBrowser>();
        view.WaitForAssertion(() => AssertCard(view, "New stack"));
        Assert.Equal("Current", view.Find(UseButton).TextContent.Trim());
        Assert.True(view.Find(UseButton).HasAttribute("disabled"));
        Assert.Equal("Stack 2 of 2", view.Find(SelectedDot + ".current-stack").GetAttribute("aria-label"));
        Assert.Empty(view.FindAll("button[aria-label^='Next stack']"));

        await view.Find("button[aria-label^='Previous stack']").ClickAsync(new MouseEventArgs());
        view.WaitForAssertion(() => AssertCard(view, "My wins"));
        Assert.Contains("2 wins", view.Find(Card).TextContent);
        Assert.Contains("Walk (x2)", view.Find(Card).TextContent);
        Assert.Equal(2, view.FindAll(Card + " .win-tile").Count);
        Assert.Empty(view.FindAll(Card + " .win-tile-menu, " + Card + " .older-row"));
        Assert.NotEmpty(view.Find(Card + " time win-local-time").TextContent);
        Assert.Equal("Use", view.Find(UseButton).TextContent.Trim());

        var navigation = _context.Services.GetRequiredService<NavigationManager>();
        var originalUri = navigation.Uri;
        await view.Find(UseButton).ClickAsync(new MouseEventArgs());
        view.WaitForAssertion(() => Assert.True(view.Find(UseButton).HasAttribute("disabled")));
        Assert.Equal("Current", view.Find(UseButton).TextContent.Trim());
        Assert.Equal(originalUri, navigation.Uri);
        Assert.Equal(older, (await _stacks.ReadCurrentAsync()).Id);
        Assert.NotNull(view.Find(SelectedDot + ".current-stack"));
    }

    [Fact]
    public async Task CreatesASingleCurrentStackAfterAllStacksAreDeleted()
    {
        await using (var db = _factory.CreateDbContext())
            await db.Stacks.ExecuteUpdateAsync(update => update.SetProperty(stack => stack.Deleted, true));

        var view = _context.Render<StackBrowser>();
        view.WaitForAssertion(() => Assert.Contains("You have no stacks", view.Markup));
        Assert.Empty(view.FindAll(".stack-scene, .stack-pager"));
        view.Find(".stack-empty button").Click();
        view.Find("#first-stack-name").Change("   ");
        await view.Find(".stack-empty form").SubmitAsync();
        Assert.Contains("Enter a stack name", view.Find("[role=alert]").TextContent);

        view.Find("#first-stack-name").Change(" Fresh start ");
        await view.Find(".stack-empty form").SubmitAsync();
        view.WaitForAssertion(() => AssertCard(view, "Fresh start"));
        Assert.Contains("0 wins", view.Find(Card).TextContent);
        Assert.Contains("No wins yet", view.Find(Card).TextContent);
        Assert.Empty(view.FindAll(".stack-pager, .stack-neighbor"));
        Assert.True(view.Find(UseButton).HasAttribute("disabled"));
        Assert.Equal("Current", view.Find(UseButton).TextContent.Trim());
        Assert.Equal(1, await _stacks.GetStackCountAsync());
    }

    [Fact]
    public async Task PagerKeepsAbsoluteIndicesAndTracksWidthAndCurrentRing()
    {
        int? clicked = null;
        var pager = _context.Render<StackPager>(parameters => parameters
            .Add(p => p.Total, 1025)
            .Add(p => p.Selected, 500)
            .Add(p => p.Current, 499)
            .Add(p => p.OnSelect, index => { clicked = index; }));
        Assert.Single(pager.FindAll(".dot"));

        await pager.InvokeAsync(() => pager.Instance.ResizeAsync(5));
        Assert.Equal(5, pager.FindAll(".dot").Count);
        Assert.Equal("Stack 499 of 1025", pager.Find(".dot").GetAttribute("aria-label"));
        Assert.Equal("Stack 501 of 1025", pager.Find(SelectedDot).GetAttribute("aria-label"));
        Assert.Equal("Stack 500 of 1025", pager.Find(".current-stack").GetAttribute("aria-label"));
        Assert.Equal("…", pager.Find(".edge-start").TextContent);
        Assert.Equal("…", pager.Find(".edge-end").TextContent);
        pager.Find(".dot[aria-label='Stack 503 of 1025']").Click();
        Assert.Equal(502, clicked);
        await pager.InvokeAsync(() => pager.Instance.ResizeAsync(3));
        Assert.Equal(3, pager.FindAll(".dot").Count);
        Assert.Equal("0", pager.Find(SelectedDot).GetAttribute("tabindex"));
    }

    [Fact]
    public async Task KeyboardJumpsAcrossWindowsAndAnEarlierSlideCannotReplaceTheLatestSelection()
    {
        await using (var db = _factory.CreateDbContext())
        {
            await db.Stacks.ExecuteUpdateAsync(update => update.SetProperty(stack => stack.Deleted, true));
            var start = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            db.Stacks.AddRange(Enumerable.Range(0, 121).Select(index => new Stack
            {
                Id = Guid.NewGuid(),
                Name = $"Stack {index}",
                CreatedAt = start.AddDays(index),
                IsArchived = index != 60,
            }));
            await db.SaveChangesAsync();
        }

        var heldSlide = _connection.SetupVoid("slide", invocation => (int)invocation.Arguments[2]! == 1);
        _connection.SetupVoid("slide", invocation => (int)invocation.Arguments[2]! != 1).SetVoidResult();
        var view = _context.Render<StackBrowser>();
        view.WaitForAssertion(() => AssertCard(view, "Stack 60"));
        var earlier = view.InvokeAsync(() => view.Instance.MoveAsync("Home"));
        view.WaitForAssertion(() => Assert.Single(heldSlide.Invocations));

        await view.InvokeAsync(() => view.Instance.MoveAsync("End"));
        view.WaitForAssertion(() => AssertCard(view, "Stack 120"));
        heldSlide.SetVoidResult();
        await earlier;
        AssertCard(view, "Stack 120");
        Assert.Equal(new[] { (60, 0), (0, 120) }, _connection.Invocations["slide"]
            .Select(call => ((int)call.Arguments[0]!, (int)call.Arguments[1]!)));
        Assert.Equal(2, Assert.Single(_connection.Invocations["reveal"]).Arguments[0]);
        Assert.Empty(view.FindAll("button[aria-label^='Next stack']"));

        await view.InvokeAsync(() => view.Instance.MoveAsync("ArrowRight"));
        AssertCard(view, "Stack 120");
        await view.InvokeAsync(() => view.Instance.MoveAsync("ArrowLeft"));
        AssertCard(view, "Stack 119");
        await view.InvokeAsync(() => view.Instance.MoveAsync("Home"));
        view.WaitForAssertion(() => AssertCard(view, "Stack 0"));
        Assert.Empty(view.FindAll("button[aria-label^='Previous stack']"));
    }

    [Fact]
    public async Task HomeStackKeepsWinActionsAndPagination()
    {
        var win = await new WinService(_factory, TimeProvider.System).CreateAsync("Read");
        var olderClicks = 0;
        var view = _context.Render<WinStackView>(parameters => parameters
            .Add(p => p.Wins, new[] { win })
            .Add(p => p.Total, 2)
            .Add(p => p.OnLoadOlder, () => { olderClicks++; }));

        Assert.Contains("Read", view.Find(".win-description").TextContent);
        Assert.Equal("#2", view.Find(".win-number").TextContent);
        Assert.Equal("Actions for win 2", view.Find(".win-tile-menu-toggle").GetAttribute("aria-label"));
        view.Find(".older-row button").Click();
        Assert.Equal(1, olderClicks);
        Assert.Empty(view.FindAll(".compact-stack"));
    }

    [Fact]
    public void HeaderAlwaysOffersLogoutAndStackNavigation()
    {
        var header = _context.Render<Header>();
        Assert.Equal("Logout", header.Find("form[method=post][action='/logout'] button[type=submit]").TextContent);
        Assert.Equal("Stacks", header.Find("a[href=stacks]").TextContent);
        Assert.Equal("Regular Wins", header.Find("a[href=regular-wins]").TextContent);
    }

    private static void AssertCard(IRenderedComponent<StackBrowser> view, string name) =>
        Assert.Equal(name, view.Find(Card + " h2").TextContent);

    private sealed class SqliteFactory(string path) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={path};Pooling=False").Options);
    }

}
