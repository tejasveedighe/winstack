using Microsoft.EntityFrameworkCore;
using WinStack.Components;
using WinStack.Data;
using WinStack.Services;

var builder = WebApplication.CreateBuilder(args);

var directory = Path.GetFullPath(
    builder.Configuration["Storage:Directory"] ?? "data",
    builder.Environment.ContentRootPath
);
Directory.CreateDirectory(directory);

var connectionString = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
{
    DataSource = Path.Combine(directory, "winstack.db"),
}.ToString();

builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<WinService>();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

var app = builder.Build();
await using (
    var db = await app
        .Services.GetRequiredService<IDbContextFactory<AppDbContext>>()
        .CreateDbContextAsync()
)
{
    await db.Database.MigrateAsync();
}

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error", createScopeForErrors: true);

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

await app.RunAsync();
