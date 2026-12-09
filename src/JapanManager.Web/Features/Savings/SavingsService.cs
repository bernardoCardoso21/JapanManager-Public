using JapanManager.Web.Data;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Features.Savings;

public class SavingsService(
    IDbContextFactory<AppDbContext> contextFactory,
    ExchangeRateService exchangeRateService,
    UserClock userClock)
{
    public async Task<SavingsOverview> GetOverviewAsync(CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var accounts = await context.Accounts.AsNoTracking()
            .OrderBy(account => account.Name)
            .ToListAsync(cancellationToken);
        var snapshots = (await context.BalanceSnapshots.AsNoTracking().ToListAsync(cancellationToken))
            .ToLookup(snapshot => snapshot.AccountId);
        var goal = await context.SavingsGoals.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

        var items = accounts
            .Select(account => new AccountBalance(account, LatestAt(snapshots[account.Id], today)))
            .ToList();
        var current = await CreatePointAsync(
            today,
            items.Where(item => item.Account.Active).Select(item => item.Latest),
            cancellationToken);

        var history = new List<SavingsPoint>();
        var dates = snapshots
            .SelectMany(group => group.Select(snapshot => snapshot.Date))
            .Where(date => date <= today)
            .Distinct()
            .Order();
        foreach (var date in dates)
        {
            history.Add(await CreatePointAsync(
                date,
                accounts.Select(account => LatestAt(snapshots[account.Id], date)),
                cancellationToken));
        }

        return new SavingsOverview(items, current, history, goal);
    }

    public async Task<IReadOnlyList<ValidationError>> AddAccountAsync(
        AccountInput input,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var accounts = await context.Accounts.ToListAsync(cancellationToken);

        var errors = ValidateName(input.Name, accounts);
        if (errors.Count > 0)
        {
            return errors;
        }

        context.Accounts.Add(new Account
        {
            Name = input.Name.Trim(),
            Currency = input.Currency,
            Type = input.Type,
        });
        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task<IReadOnlyList<ValidationError>> UpdateAccountAsync(
        Guid id,
        AccountInput input,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var accounts = await context.Accounts.ToListAsync(cancellationToken);
        if (accounts.Find(account => account.Id == id) is not { } target)
        {
            return [new(nameof(AccountInput.Name), "This account no longer exists.")];
        }

        var errors = ValidateName(input.Name, accounts.Where(account => account.Id != id));
        if (input.Currency != target.Currency
            && await context.BalanceSnapshots.AnyAsync(snapshot => snapshot.AccountId == id, cancellationToken))
        {
            errors.Add(new(
                nameof(AccountInput.Currency),
                "The currency can't change once the account has balances."));
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        target.Name = input.Name.Trim();
        target.Currency = input.Currency;
        target.Type = input.Type;
        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task SetActiveAsync(Guid id, bool active, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.Accounts.Where(account => account.Id == id).ExecuteUpdateAsync(
            setters => setters.SetProperty(account => account.Active, active),
            cancellationToken);
    }

    // Shared with the seed importer.
    public static List<ValidationError> Validate(SavingsGoalInput input)
    {
        var errors = new List<ValidationError>();
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            errors.Add(new(nameof(SavingsGoalInput.Name), "Enter a name."));
        }

        errors.AddRange(
            ExpenseService.ValidateAmount(input.Target, input.Currency, nameof(SavingsGoalInput.Target)));

        if (input.TargetDate is null)
        {
            errors.Add(new(nameof(SavingsGoalInput.TargetDate), "Enter a target date."));
        }

        return errors;
    }

    public async Task<IReadOnlyList<ValidationError>> SaveGoalAsync(
        SavingsGoalInput input,
        CancellationToken cancellationToken)
    {
        var errors = Validate(input);
        if (errors.Count > 0 || input.Target is not { } amount || input.TargetDate is not { } targetDate)
        {
            return errors;
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var goal = await context.SavingsGoals.SingleOrDefaultAsync(cancellationToken);
        if (goal is null)
        {
            goal = new SavingsGoal { Target = new Money(amount, input.Currency) };
            context.SavingsGoals.Add(goal);
        }

        goal.Name = input.Name.Trim();
        goal.Target = new Money(amount, input.Currency);
        goal.TargetDate = targetDate;
        await context.SaveChangesAsync(cancellationToken);
        return errors;
    }

    public async Task<BalancesResult> SaveBalancesAsync(
        BalancesInput input,
        bool replace,
        CancellationToken cancellationToken)
    {
        var today = await userClock.GetTodayAsync(cancellationToken);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var accounts = await context.Accounts.ToDictionaryAsync(account => account.Id, cancellationToken);

        var errors = new List<ValidationError>();
        if (input.Date is not { } date)
        {
            errors.Add(new(nameof(BalancesInput.Date), "Enter a date."));
            return new BalancesResult(errors, []);
        }

        if (date > today)
        {
            errors.Add(new(nameof(BalancesInput.Date), "The date can't be in the future."));
        }

        var entries = input.Entries.Where(entry => entry.Balance is not null).ToList();
        if (entries.Count == 0)
        {
            errors.Add(new(nameof(BalancesInput.Entries), "Enter at least one balance."));
        }

        var balances = new List<(Account Account, Money Balance)>();
        foreach (var entry in entries)
        {
            if (entry.Balance is not { } amount || !accounts.TryGetValue(entry.AccountId, out var account))
            {
                errors.Add(new(nameof(BalancesInput.Entries), "An account no longer exists. Reload the page."));
                continue;
            }

            // A balance can be negative, so only its size and decimals are checked.
            var invalid = ExpenseService
                .ValidateAmount(Math.Abs(amount), account.Currency, nameof(BalancesInput.Entries), allowZero: true)
                .Select(error => error with { Message = $"{account.Name}: {error.Message}" })
                .ToList();
            errors.AddRange(invalid);
            if (invalid.Count == 0)
            {
                balances.Add((account, new Money(amount, account.Currency)));
            }
        }

        if (errors.Count > 0)
        {
            return new BalancesResult(errors, []);
        }

        var existing = await context.BalanceSnapshots
            .Where(snapshot => snapshot.Date == date)
            .ToDictionaryAsync(snapshot => snapshot.AccountId, cancellationToken);
        var clashes = balances
            .Where(item => existing.ContainsKey(item.Account.Id))
            .Select(item => item.Account.Name)
            .ToList();
        if (!replace && clashes.Count > 0)
        {
            return new BalancesResult(errors, clashes);
        }

        foreach (var (account, balance) in balances)
        {
            if (existing.TryGetValue(account.Id, out var snapshot))
            {
                snapshot.Balance = balance;
            }
            else
            {
                context.BalanceSnapshots.Add(
                    new BalanceSnapshot { AccountId = account.Id, Date = date, Balance = balance });
            }
        }

        // A single save is one transaction.
        await context.SaveChangesAsync(cancellationToken);
        return new BalancesResult(errors, []);
    }

    private static BalanceSnapshot? LatestAt(IEnumerable<BalanceSnapshot> snapshots, DateOnly date) =>
        snapshots.Where(snapshot => snapshot.Date <= date).MaxBy(snapshot => snapshot.Date);

    private static List<ValidationError> ValidateName(string name, IEnumerable<Account> others)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return [new(nameof(AccountInput.Name), "Enter a name.")];
        }

        return others.Any(account => string.Equals(account.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ? [new(nameof(AccountInput.Name), "An account with this name already exists.")]
            : [];
    }

    private async Task<SavingsPoint> CreatePointAsync(
        DateOnly date,
        IEnumerable<BalanceSnapshot?> snapshots,
        CancellationToken cancellationToken) =>
        new(
            date,
            snapshots.OfType<BalanceSnapshot>().Select(snapshot => snapshot.Balance).ToList(),
            await exchangeRateService.GetAsync(date, cancellationToken));
}
