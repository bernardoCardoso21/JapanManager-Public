using System.Security.Claims;
using JapanManager.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Auth;

// The app has exactly one account, created and reset from the command line because there is no registration or email.
public class AccountService(UserManager<IdentityUser> userManager)
{
    public Task<bool> ExistsAsync(CancellationToken cancellationToken) =>
        userManager.Users.AnyAsync(cancellationToken);

    public async Task<IReadOnlyList<ValidationError>> CreateAsync(
        string userName,
        string password,
        CancellationToken cancellationToken)
    {
        if (await ExistsAsync(cancellationToken))
        {
            return [new("UserName", "An account already exists. Use reset-password to change its password.")];
        }

        var result = await userManager.CreateAsync(new IdentityUser(userName.Trim()), password);
        return ToErrors(result);
    }

    public async Task<IReadOnlyList<ValidationError>> ResetPasswordAsync(
        string password,
        CancellationToken cancellationToken)
    {
        var user = await userManager.Users.SingleOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return [new("UserName", "No account exists yet. Use create-account first.")];
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var errors = ToErrors(await userManager.ResetPasswordAsync(user, token, password));
        if (errors.Count > 0)
        {
            return errors;
        }

        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);
        return errors;
    }

    // Changing the password or signing out changes the security stamp, which ends every other session.
    public async Task<bool> IsSessionValidAsync(ClaimsPrincipal principal)
    {
        var user = await userManager.GetUserAsync(principal);
        return user is not null
            && principal.FindFirstValue(userManager.Options.ClaimsIdentity.SecurityStampClaimType)
                == await userManager.GetSecurityStampAsync(user);
    }

    public async Task SignOutEverywhereAsync(ClaimsPrincipal principal)
    {
        if (await userManager.GetUserAsync(principal) is { } user)
        {
            await userManager.UpdateSecurityStampAsync(user);
        }
    }

    private static IReadOnlyList<ValidationError> ToErrors(IdentityResult result) =>
        [.. result.Errors.Select(error => new ValidationError(error.Code, error.Description))];
}
