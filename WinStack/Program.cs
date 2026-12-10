using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using WinStack.Components;
using WinStack.Data;
using WinStack.Services;

var builder = WebApplication.CreateBuilder(args);

var directory = Path.GetFullPath(
    builder.Configuration["Storage:Directory"] ?? "data",
    builder.Environment.ContentRootPath
);
Directory.CreateDirectory(directory);

const string databaseName = "winstack.db";

var connectionString = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
{
    DataSource = Path.Combine(directory, databaseName),
}.ToString();

builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<WinService>();
builder.Services.AddScoped<StackService>();
builder.Services.AddScoped<DialogService>();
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
app.UseRouting();
app.UseAntiforgery();
app.MapStaticAssets();
app.UseStaticFiles();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

await app.RunAsync();
