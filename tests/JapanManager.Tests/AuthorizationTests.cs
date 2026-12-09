using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace JapanManager.Tests;

public sealed class AuthorizationTests : IDisposable
{
    private readonly AppFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("/")]
    [InlineData("/money/expenses")]
    [InlineData("/settings")]
    [InlineData("/export/json")]
    [InlineData("/export/expenses.csv")]
    [InlineData("/no-such-page")]
    public async Task Get_Anonymous_RedirectsToLogin(string path)
    {
        var response = await _factory.CreateAnonymousClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/login", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task BlazorNegotiate_Anonymous_IsRefused()
    {
        var response = await _factory.CreateAnonymousClient().PostAsync("/_blazor/negotiate?negotiateVersion=1", null);

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized });
    }

    [Fact]
    public async Task Health_Anonymous_ReturnsHealthyWithoutDetails()
    {
        var response = await _factory.CreateAnonymousClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/lib/bootstrap/dist/css/bootstrap.min.css")]
    [InlineData("/_framework/blazor.web.js")]
    public async Task StaticAsset_Anonymous_IsServed(string path)
    {
        var response = await _factory.CreateAnonymousClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task LoginPage_Anonymous_IsShown()
    {
        var response = await _factory.CreateAnonymousClient().GetAsync("/account/login");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public void Endpoints_Never_IncludeRegistration()
    {
        var patterns = _factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText ?? "");

        Assert.DoesNotContain(patterns, pattern => pattern.Contains("register", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Register_SignedIn_ReturnsNotFound()
    {
        var client = await _factory.CreateSignedInClientAsync();

        var response = await client.GetAsync("/account/register");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Get_SignedIn_ReturnsPage()
    {
        var client = await _factory.CreateSignedInClientAsync();

        var response = await client.GetAsync("/money/expenses");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example/")]
    [InlineData("/\\evil.example/")]
    public async Task Login_ExternalReturnUrl_RedirectsHome(string returnUrl)
    {
        await _factory.CreateAccountAsync();

        var response = await _factory.PostLoginAsync(_factory.CreateAnonymousClient(), AppFactory.UserName, AppFactory.Password, returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(new Uri("https://localhost/"), response.Headers.Location);
    }

    [Fact]
    public async Task Login_LocalReturnUrl_RedirectsThere()
    {
        await _factory.CreateAccountAsync();

        var response = await _factory.PostLoginAsync(_factory.CreateAnonymousClient(), AppFactory.UserName, AppFactory.Password, "/money/expenses");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(new Uri("https://localhost/money/expenses"), response.Headers.Location);
    }

    [Fact]
    public async Task Login_WrongPassword_StaysAnonymous()
    {
        await _factory.CreateAccountAsync();
        var client = _factory.CreateAnonymousClient();

        var response = await _factory.PostLoginAsync(client, AppFactory.UserName, "not the right password");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task Login_AfterFiveFailures_RefusesCorrectPassword()
    {
        await _factory.CreateAccountAsync();
        var client = _factory.CreateAnonymousClient();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await _factory.PostLoginAsync(client, AppFactory.UserName, "not the right password");
        }

        var response = await _factory.PostLoginAsync(client, AppFactory.UserName, AppFactory.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Too many failed attempts", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Logout_WithoutAntiforgeryToken_StaysSignedInAndRedirectsHome()
    {
        var client = await _factory.CreateSignedInClientAsync();

        var response = await client.PostAsync("/account/logout", new FormUrlEncodedContent([]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task Logout_WithAntiforgeryToken_SignsOut()
    {
        var client = await _factory.CreateSignedInClientAsync();
        var token = await AppFactory.GetAntiforgeryTokenAsync(client, "/");

        var response = await client.PostAsync("/account/logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/")).StatusCode);
    }
}
