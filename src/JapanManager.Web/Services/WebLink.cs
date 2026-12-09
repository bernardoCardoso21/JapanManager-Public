namespace JapanManager.Web.Services;

public static class WebLink
{
    // Anything else, such as a javascript: URL, must never end up in an href.
    public static bool IsWebLink(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
