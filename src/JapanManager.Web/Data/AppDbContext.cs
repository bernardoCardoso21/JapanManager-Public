using JapanManager.Web.Features.Budget;
using JapanManager.Web.Features.Documents;
using JapanManager.Web.Features.Expenses;
using JapanManager.Web.Features.Savings;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Features.Study;
using JapanManager.Web.Features.Tasks;
using JapanManager.Web.Features.WorkHours;
using JapanManager.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace JapanManager.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<AppSettings> Settings => Set<AppSettings>();

    public DbSet<TaskSection> TaskSections => Set<TaskSection>();

    public DbSet<RelocationTask> Tasks => Set<RelocationTask>();

    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<RecurringRule> RecurringRules => Set<RecurringRule>();

    public DbSet<RelocationFund> RelocationFunds => Set<RelocationFund>();

    public DbSet<MonthlyBudget> MonthlyBudgets => Set<MonthlyBudget>();

    public DbSet<MonthlyBudgetChange> MonthlyBudgetChanges => Set<MonthlyBudgetChange>();

    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<BalanceSnapshot> BalanceSnapshots => Set<BalanceSnapshot>();

    public DbSet<SavingsGoal> SavingsGoals => Set<SavingsGoal>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<StudyActivity> StudyActivities => Set<StudyActivity>();

    public DbSet<StudyLog> StudyLogs => Set<StudyLog>();

    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<Shift> Shifts => Set<Shift>();

    public DbSet<BreakPeriod> BreakPeriods => Set<BreakPeriod>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
