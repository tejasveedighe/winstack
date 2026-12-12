using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using WinStack.Components;
using WinStack.Data;
using WinStack.Services;

Console.WriteLine("WinStack entered managed startup");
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

builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(new Storage(connectionString,
    builder.Configuration.GetConnectionString("Postgres")));
builder.Services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());
builder.Services.AddHostedService<RolloverWorker>();
var accounts = builder.Configuration.GetValue<bool>("Accounts:Enabled");
if (accounts)
{
    builder.Services.AddIdentity<IdentityUser, IdentityRole>(options => options.Password.RequiredLength = 12)
        .AddEntityFrameworkStores<AppDbContext>();
    builder.Services.ConfigureApplicationCookie(options => options.LoginPath = "/account");
    builder.Services.AddAuthorization(options => options.FallbackPolicy =
        new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
}
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<WinService>();
builder.Services.AddScoped<StackService>();
builder.Services.AddScoped<DialogService>();
builder.Services.AddScoped<Transfer>();
builder.Services.AddScoped<Statistics>();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

var app = builder.Build();
await using (
    var db = await app
        .Services.GetRequiredService<IDbContextFactory<AppDbContext>>()
        .CreateDbContextAsync()
)
{
    app.Logger.LogInformation("Checking migrations for {Provider}", db.Database.ProviderName);
    await db.Database.MigrateAsync();
    if (!accounts && await db.Users.AnyAsync())
        throw new InvalidOperationException("Enable Accounts:Enabled to open an owned database.");
}

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error", createScopeForErrors: true);

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseRouting();
if (accounts)
{
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapOwner(builder.Configuration["Accounts:SetupKey"]);
}
app.UseAntiforgery();
app.MapGet("/backup/json", async (Transfer transfer) => Results.File(
    System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(await transfer.ExportAsync()), "application/json", "winstack.json"));
if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("Postgres")))
    app.MapGet("/backup/sqlite", async (Transfer transfer) => Results.File(
        await transfer.SnapshotAsync(), "application/octet-stream", "winstack.db"));
app.MapStaticAssets();
app.UseStaticFiles();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Logger.LogInformation("Database checks complete, starting web server");
await app.RunAsync();
