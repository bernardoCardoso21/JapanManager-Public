using System.Text;
using JapanManager.Web.Services;

namespace JapanManager.Web.Features.Auth;

// Passwords are typed at a hidden prompt, never passed as arguments or piped, so they stay out of shell history.
public static class AccountCommands
{
    public static async Task<int> CreateAccountAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        if (await accounts.ExistsAsync(cancellationToken))
        {
            Console.Error.WriteLine("An account already exists. Use reset-password to change its password.");
            return 1;
        }

        if (!CanPrompt())
        {
            return 1;
        }

        Console.Write("User name: ");
        var userName = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(userName))
        {
            Console.Error.WriteLine("A user name is required.");
            return 1;
        }

        return ReadNewPassword() is { } password
            ? Report(await accounts.CreateAsync(userName, password, cancellationToken), $"Created the account '{userName}'.")
            : 1;
    }

    public static async Task<int> ResetPasswordAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        if (!CanPrompt())
        {
            return 1;
        }

        return ReadNewPassword() is { } password
            ? Report(await accounts.ResetPasswordAsync(password, cancellationToken), "Password changed and lockout cleared.")
            : 1;
    }

    private static bool CanPrompt()
    {
        if (!Console.IsInputRedirected)
        {
            return true;
        }

        Console.Error.WriteLine("Run this command in an interactive terminal, for example with 'docker compose run --rm -it'.");
        return false;
    }

    private static string? ReadNewPassword()
    {
        var password = ReadHidden("Password (at least 15 characters): ");
        if (password != ReadHidden("Repeat the password: "))
        {
            Console.Error.WriteLine("The passwords don't match.");
            return null;
        }

        return password;
    }

    private static string ReadHidden(string prompt)
    {
        Console.Write(prompt);
        var text = new StringBuilder();
        while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                text.Length = Math.Max(0, text.Length - 1);
            }
            else if (!char.IsControl(key.KeyChar))
            {
                text.Append(key.KeyChar);
            }
        }

        Console.WriteLine();
        return text.ToString();
    }

    private static int Report(IReadOnlyList<ValidationError> errors, string success)
    {
        foreach (var error in errors)
        {
            Console.Error.WriteLine(error.Message);
        }

        if (errors.Count == 0)
        {
            Console.WriteLine(success);
        }

        return errors.Count == 0 ? 0 : 1;
    }
}
