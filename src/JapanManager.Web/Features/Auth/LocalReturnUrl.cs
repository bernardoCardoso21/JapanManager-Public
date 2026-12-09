namespace JapanManager.Web.Features.Auth;

public static class LocalReturnUrl
{
    // Same rule as ASP.NET Core's IsLocalUrl: a single leading slash, so "//host" and "/\host" can't leave the app.
    public static string OrHome(string? url) =>
        url is ['/'] or ['/', not ('/' or '\\'), ..] && !url.Any(char.IsControl) ? url : "/";
}
