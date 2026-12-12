using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WinStack.Data;

namespace WinStack.Services;

public static class Accounts
{
    public static void MapOwner(this WebApplication app, string? registrationKey)
    {
        app.MapGet("/account", async (HttpContext context, IAntiforgery csrf, AppDbContext db) =>
        {
            var token = csrf.GetAndStoreTokens(context);
            var register = !await db.Users.AnyAsync();
            var prompt = register ? "Register owner" : "Sign in";
            var key = register ? """<label>Setup key <input type="password" required name="key"></label>""" : "";
            var error = context.Request.Query.ContainsKey("error") ? "Please check your credentials and try again." : "";
            return Results.Content($$"""
                <!doctype html><html lang="en"><meta name="viewport" content="width=device-width">
                <title>{{prompt}} · WinStack</title><style>

                body{background:#101815;color:white;font:18px system-ui;margin:12vh auto;width:min(90%,24rem)}
                input,button{display:block;width:100%;box-sizing:border-box;padding:.8rem;margin:.4rem 0 1rem}
                </style><h1>{{prompt}}</h1><p>{{error}}</p><form method="post">
                <input type="hidden" name="{{token.FormFieldName}}" value="{{token.RequestToken}}">
                <label>Username <input name="username" required autocomplete="username"></label>
                <label>Password <input type="password" required name="password"></label>
                {{key}}<button>{{prompt}}</button></form></html>
                """, "text/html");
        }).AllowAnonymous();

        app.MapPost("/account", async (HttpContext context, IAntiforgery csrf, AppDbContext db,
            UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) =>
        {
            if (!await csrf.IsRequestValidAsync(context)) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync();
            string name = form["username"].ToString(), password = form["password"].ToString();
            var failure = Results.Redirect("/account?error");
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            if (!await db.Users.AnyAsync())
            {
                if (string.IsNullOrWhiteSpace(registrationKey) || form["key"].ToString() != registrationKey)
                    return failure;
                var owner = new IdentityUser(name);
                if (!(await users.CreateAsync(owner, password)).Succeeded) return failure;
                await db.Stacks.IgnoreQueryFilters().ExecuteUpdateAsync(u => u.SetProperty(s => s.UserId, owner.Id));
                await db.RegularWins.IgnoreQueryFilters().ExecuteUpdateAsync(u => u.SetProperty(w => w.UserId, owner.Id));
            }
            await transaction.CommitAsync();
            var result = await signIn.PasswordSignInAsync(name, password, false, lockoutOnFailure: true);
            return result.Succeeded ? Results.LocalRedirect("/") : failure;
        }).AllowAnonymous();

        app.MapPost("/logout", async (HttpContext context, IAntiforgery csrf, SignInManager<IdentityUser> signIn) =>
        {
            if (!await csrf.IsRequestValidAsync(context)) return Results.BadRequest();
            await signIn.SignOutAsync();
            return Results.LocalRedirect("/account");
        });
    }
}
