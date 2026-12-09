using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace JapanManager.Web.Features.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // The form has no fields to bind, so the antiforgery token is checked explicitly.
        endpoints.MapPost("/account/logout", async (
            HttpContext context,
            IAntiforgery antiforgery,
            AccountService accounts,
            SignInManager<IdentityUser> signInManager) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                return Results.LocalRedirect("/");
            }

            await accounts.SignOutEverywhereAsync(context.User);
            await signInManager.SignOutAsync();
            return Results.LocalRedirect(AccountRegistration.LoginPath);
        });

        return endpoints;
    }
}
