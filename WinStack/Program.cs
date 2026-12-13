using Microsoft.AspNetCore.Components.Authorization;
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

builder.Services.AddSingleton(new Storage(connectionString,
    builder.Configuration.GetConnectionString("Postgres")));
builder.Services.AddScoped(sp => sp.GetRequiredService<Storage>().CreateDbContext());
builder.Services.AddHostedService<RolloverWorker>();
builder.Services.AddScoped<IDbContextFactory<AppDbContext>>(sp =>
{
    // Interactive Server supplies the circuit principal before components are initialized.
    var state = sp.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync();
    return sp.GetRequiredService<Storage>().ForUser(Accounts.UserId(state.GetAwaiter().GetResult().User));
});
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options => options.Password.RequiredLength = 12)
    .AddEntityFrameworkStores<AppDbContext>();
builder.Services.ConfigureApplicationCookie(options => options.LoginPath = "/login");
builder.Services.AddAuthorization(options => options.FallbackPolicy =
    new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<WinService>();
builder.Services.AddScoped<StackService>();
builder.Services.AddScoped<DialogService>();
builder.Services.AddScoped<Transfer>();
builder.Services.AddScoped<Statistics>();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

var app = builder.Build();
await using (var db = app.Services.GetRequiredService<Storage>().CreateDbContext())
{
    app.Logger.LogInformation("Checking migrations for {Provider}", db.Database.ProviderName);
    await db.Database.MigrateAsync();
}

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error", createScopeForErrors: true);

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapAccounts();
app.UseAntiforgery();
app.MapGet("/backup/json", async (HttpContext context, Storage storage) =>
{
    var transfer = new Transfer(storage.ForUser(Accounts.UserId(context.User)));
    return Results.File(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(await transfer.ExportAsync()),
        "application/json", "winstack.json");
});
app.MapStaticAssets().AllowAnonymous();
app.UseStaticFiles();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Logger.LogInformation("Database checks complete, starting web server");
await app.RunAsync();
