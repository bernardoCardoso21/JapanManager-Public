using JapanManager.Web.Data;
using JapanManager.Web.Features.Auth;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace JapanManager.Tests;

public sealed class AccountServiceTests : IDisposable
{
    private const string Password = "correct horse battery staple";

    private readonly TestDatabase _database = new();
    private readonly ServiceProvider _provider;
    private readonly AsyncServiceScope _scope;
    private readonly AccountService _service;

    public AccountServiceTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton<IDbContextFactory<AppDbContext>>(_database);
        services.AddScoped(_ => _database.CreateDbContext());
        services.AddAppIdentity();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
        _service = _scope.ServiceProvider.GetRequiredService<AccountService>();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _database.Dispose();
    }

    [Fact]
    public async Task CreateAsync_NoAccount_CreatesIt()
    {
        var errors = await _service.CreateAsync("demo", Password, CancellationToken.None);

        Assert.Empty(errors);
        await using var context = _database.CreateDbContext();
        Assert.Equal("demo", Assert.Single(await context.Users.ToListAsync()).UserName);
    }

    [Fact]
    public async Task CreateAsync_AccountExists_RefusesSecondAccount()
    {
        await _service.CreateAsync("demo", Password, CancellationToken.None);

        var errors = await _service.CreateAsync("someone", Password, CancellationToken.None);

        Assert.Single(errors);
        await using var context = _database.CreateDbContext();
        Assert.Single(await context.Users.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_ShortPassword_Refuses()
    {
        var errors = await _service.CreateAsync("demo", "only14chars!!!", CancellationToken.None);

        Assert.NotEmpty(errors);
        await using var context = _database.CreateDbContext();
        Assert.Empty(await context.Users.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_LongPasswordWithoutSymbolsOrDigits_IsAccepted()
    {
        var errors = await _service.CreateAsync("demo", "lowercase only passphrase", CancellationToken.None);

        Assert.Empty(errors);
    }

    [Fact]
    public async Task ResetPasswordAsync_ExistingAccount_ChangesPasswordAndUnlocks()
    {
        await _service.CreateAsync("demo", Password, CancellationToken.None);
        var users = _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByNameAsync("demo");
        Assert.NotNull(user);
        await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddHours(1));

        var errors = await _service.ResetPasswordAsync("a brand new long passphrase", CancellationToken.None);

        Assert.Empty(errors);
        user = await users.FindByNameAsync("demo");
        Assert.NotNull(user);
        Assert.True(await users.CheckPasswordAsync(user, "a brand new long passphrase"));
        Assert.False(await users.CheckPasswordAsync(user, Password));
        Assert.False(await users.IsLockedOutAsync(user));
    }

    [Fact]
    public async Task ResetPasswordAsync_ShortPassword_KeepsOldPassword()
    {
        await _service.CreateAsync("demo", Password, CancellationToken.None);

        var errors = await _service.ResetPasswordAsync("short", CancellationToken.None);

        Assert.NotEmpty(errors);
        var users = _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = await users.FindByNameAsync("demo");
        Assert.NotNull(user);
        Assert.True(await users.CheckPasswordAsync(user, Password));
    }

    [Fact]
    public async Task ResetPasswordAsync_NoAccount_ReturnsError()
    {
        var errors = await _service.ResetPasswordAsync("a brand new long passphrase", CancellationToken.None);

        Assert.Single(errors);
    }

    [Fact]
    public async Task IsSessionValidAsync_StampUnchanged_ReturnsTrue()
    {
        var principal = await SignInAsync();

        Assert.True(await _service.IsSessionValidAsync(principal));
    }

    [Fact]
    public async Task IsSessionValidAsync_AfterResetPassword_ReturnsFalse()
    {
        var principal = await SignInAsync();

        await _service.ResetPasswordAsync("a brand new long passphrase", CancellationToken.None);

        Assert.False(await _service.IsSessionValidAsync(principal));
    }

    [Fact]
    public async Task IsSessionValidAsync_AfterSignOutEverywhere_ReturnsFalse()
    {
        var principal = await SignInAsync();

        await _service.SignOutEverywhereAsync(principal);

        Assert.False(await _service.IsSessionValidAsync(principal));
    }

    [Fact]
    public async Task IsSessionValidAsync_Anonymous_ReturnsFalse()
    {
        await _service.CreateAsync("demo", Password, CancellationToken.None);

        Assert.False(await _service.IsSessionValidAsync(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    private async Task<ClaimsPrincipal> SignInAsync()
    {
        await _service.CreateAsync("demo", Password, CancellationToken.None);
        var user = await _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>().FindByNameAsync("demo");
        Assert.NotNull(user);
        return await _scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<IdentityUser>>().CreateAsync(user);
    }
}
