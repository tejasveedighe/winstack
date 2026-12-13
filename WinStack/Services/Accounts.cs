using System.Security.Claims;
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
            var result = await signIn.PasswordSignInAsync(form["username"].ToString().Trim(),
                form["password"].ToString(), false, lockoutOnFailure: true);
            return Results.LocalRedirect(result.Succeeded ? "/" : "/login?error");
        }).AllowAnonymous();

        app.MapPost("/register", async (HttpContext context, IAntiforgery csrf, AppDbContext db,
            UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, TimeProvider clock) =>
        {
            if (!await csrf.IsRequestValidAsync(context)) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync();
            var failure = Results.LocalRedirect("/register?error");
            await using var transaction = await db.Database.BeginTransactionAsync();
            var user = new IdentityUser(form["username"].ToString().Trim());
            if (!(await users.CreateAsync(user, form["password"].ToString())).Succeeded) return failure;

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

    private static IResult Form(HttpContext context, IAntiforgery csrf, bool register)
    {
        var token = csrf.GetAndStoreTokens(context);
        var prompt = register ? "Create account" : "Sign in";
        var error = !context.Request.Query.ContainsKey("error") ? "" : register
            ? "Registration failed. Check your password and try a different username."
            : "Sign-in failed. Check your username and password.";
        var link = register ? """Already registered? <a href="/login">Sign in</a>"""
            : """New to WinStack? <a href="/register">Register</a>""";
        return Results.Content($$"""
            <!doctype html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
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
                    <p role="alert">{{error}}</p>
                    <form method="post" action="{{(register ? "/register" : "/login")}}">
                        <input type="hidden" name="{{token.FormFieldName}}" value="{{token.RequestToken}}">
                        <label>Username <input name="username" required maxlength="256" autocomplete="username"></label>
                        <label>Password <input type="password" required name="password" autocomplete="{{(register ? "new" : "current")}}"{{(register ? " aria-describedby=\"password-help\"" : "")}}></label>
                        {{(register ? "<p id=\"password-help\">Use at least 12 characters with uppercase and lowercase letters, a number and a symbol.</p>" : "")}}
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
