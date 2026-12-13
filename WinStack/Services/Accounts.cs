using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using WinStack.Data;
using WinStack.Models;

namespace WinStack.Services;

public static class Accounts
{
    public static string UserId(ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();

    public static void MapAccounts(this WebApplication app)
    {
        app.MapGet("/account", () => Results.LocalRedirect("/login")).AllowAnonymous();

        app.MapGet("/login", (HttpContext context, IAntiforgery csrf) =>
            Form(context, csrf, false)).AllowAnonymous();
        app.MapGet("/register", (HttpContext context, IAntiforgery csrf) =>
            Form(context, csrf, true)).AllowAnonymous();

        app.MapPost("/login", async (HttpContext context, IAntiforgery csrf, SignInManager<IdentityUser> signIn) =>
        {
            if (!await csrf.IsRequestValidAsync(context)) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync();
            var username = form["username"].ToString().Trim();
            var password = form["password"].ToString();
            if (username.Length == 0 || password.Length == 0)
                return Form(context, csrf, false, username, "Enter both your username and password.");

            var result = await signIn.PasswordSignInAsync(username, password, false, lockoutOnFailure: true);
            return result.Succeeded
                ? Results.LocalRedirect("/")
                : Form(context, csrf, false, username, "The username or password is incorrect. Check both and try again.");
        }).AllowAnonymous();

        app.MapPost("/register", async (HttpContext context, IAntiforgery csrf, AppDbContext db,
            UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, TimeProvider clock) =>
        {
            if (!await csrf.IsRequestValidAsync(context)) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync();
            var username = form["username"].ToString().Trim();
            if (username.Length is 0 or > 256)
                return Form(context, csrf, true, username, "Enter a username between 1 and 256 characters.");

            await using var transaction = await db.Database.BeginTransactionAsync();
            var user = new IdentityUser(username);
            var result = await users.CreateAsync(user, form["password"].ToString());
            if (!result.Succeeded)
            {
                var errors = result.Errors.Select(error => error.Code switch
                {
                    nameof(IdentityErrorDescriber.DuplicateUserName) => "That username is taken. Choose another or sign in.",
                    nameof(IdentityErrorDescriber.InvalidUserName) => "Use letters A–Z, numbers or these characters in your username: . _ @ + -",
                    _ => error.Description
                });
                return Form(context, csrf, true, username, string.Join(" ", errors));
            }

            var now = clock.GetUtcNow().UtcDateTime;
            var stack = new Stack { Id = Guid.CreateVersion7(), UserId = user.Id, Name = "My wins", CreatedAt = now };
            db.Stacks.Add(stack);
            StackService.AppendVersion(db, stack, 1, now, now);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            await signIn.SignInAsync(user, false);
            return Results.LocalRedirect("/");
        }).AllowAnonymous();

        app.MapPost("/logout", async (HttpContext context, IAntiforgery csrf, SignInManager<IdentityUser> signIn) =>
        {
            if (!await csrf.IsRequestValidAsync(context)) return Results.BadRequest();
            await signIn.SignOutAsync();
            return Results.LocalRedirect("/login");
        });
    }

    private static IResult Form(HttpContext context, IAntiforgery csrf, bool register,
        string username = "", string error = "")
    {
        var token = csrf.GetAndStoreTokens(context);
        var prompt = register ? "Create account" : "Sign in";
        var link = register ? """Already registered? <a href="/login">Sign in</a>"""
            : """New to WinStack? <a href="/register">Register</a>""";
        return Results.Content($$"""
            <!doctype html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <script defer src="/js/accounts.js"></script>
                <title>{{prompt}} · WinStack</title>
                <link rel="stylesheet" href="/app.css">
                <link rel="stylesheet" href="/accounts.css">
            </head>
            <body>
            <main>
                <div class="intro">
                    <div class="wordmark"><span class="brand-mark" aria-hidden="true"></span>WinStack</div>
                    <p class="headline">Wins are wins, <span>no matter how small.</span></p>
                    <div class="stacks" aria-hidden="true">
                        <div><i></i><i></i></div>
                        <div><i></i><i></i><i></i><i></i></div>
                        <div><i></i></div>
                        <div><i></i><i></i><i></i><i></i><i></i></div>
                        <div><i></i><i></i><i></i></div>
                    </div>
                    <p class="caption">Counting and stacking wins is better than sulking over losses.</p>
                </div>
                <section>
                    <h1>{{prompt}}</h1>
                    <p role="alert">{{HtmlEncoder.Default.Encode(error)}}</p>
                    <form method="post" action="{{(register ? "/register" : "/login")}}">
                        <input type="hidden" name="{{token.FormFieldName}}" value="{{token.RequestToken}}">
                        <label>Username
                            <input name="username" required maxlength="256" autocomplete="username"
                                   value="{{HtmlEncoder.Default.Encode(username)}}" aria-describedby="username-help">
                        </label>
                        <p class="field-help" id="username-help" aria-live="polite"></p>
                        <label>Password
                            <input type="password" required name="password" aria-describedby="password-help"
                                   autocomplete="{{(register ? "new-password" : "current-password")}}"{{(register ? " minlength=12" : "")}}>
                        </label>
                        <p class="field-help" id="password-help" aria-live="polite">{{(register ? "Use at least 12 characters with uppercase and lowercase letters, a number and a symbol." : "")}}</p>
                        <button>{{prompt}}</button>
                    </form>
                    <p class="switch">{{link}}</p>
                </section>
            </main>
            </body>
            </html>
            """, "text/html");
    }
}
