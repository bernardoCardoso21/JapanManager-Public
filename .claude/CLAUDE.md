# CLAUDE.md — JapanManager

Personal app to manage a relocation from Portugal to Japan and keep using it day to day afterwards. It is also a portfolio piece, so code quality and a readable git history matter.

**Features:** `docs/README.md` has the status, order and decisions. Each feature has a doc in `docs/features/` with its rules and the requirements sections to read. Build one with `/feature <number>`.

If they disagree: this file first, then the feature doc, then the requirements.

## Guiding principles

- **Keep it simple.** One user (me), one app. No microservices, no CQRS, no MediatR, no generic repositories. Add an abstraction only when there is a second real use for it.
- **Small, reviewable steps.** One feature or fix per change. Stop and summarise before large refactors.
- **Ask before:** adding NuGet packages, changing the database schema in a way that drops data, or changing the project structure.
- **Never** commit secrets (API keys, connection strings with passwords). Use `dotnet user-secrets` locally and environment variables in production.

## Stack

- .NET 10, C#, solution format `.slnx`
- Blazor Web App — **Interactive Server**, global interactivity
- EF Core + SQLite (single file DB; easy backup and sync)
- xUnit for tests
- Authentication: ASP.NET Core Identity with a single account (F14). Runs locally in Docker Desktop, bound to 127.0.0.1; see `docs/operations.md`
- UI: built-in Bootstrap from the template; no extra component library unless agreed

## Solution layout

```
JapanManager.slnx
docs/
  README.md            # Feature status, order and decisions
  features/            # One doc per feature
seed/                  # Sample seed data; seed.local.json is gitignored
src/JapanManager.Web/
  Components/          # Layout, shared UI components
  Features/            # One folder per feature (vertical slices)
    Tasks/             # Relocation tasks grouped by section
    Budget/            # Relocation fund + monthly budget, planned vs actual
    Expenses/          # Daily expense tracker, recurring expenses
    Savings/           # Accounts, balances, savings goal, runway
    Study/             # Japanese study log + streaks
    WorkHours/         # Part-time work hours log
    Documents/         # Document vault
    Dashboard/
    Settings/          # Time zone, planning rate, key dates
    Auth/              # Login, logout, the single account and its commands
  Data/                # AppDbContext, EF configurations, migrations
  Services/            # Cross-cutting services (money, exchange rates, clock, seed importer)
tests/JapanManager.Tests/
```

Each feature folder holds its entities, a service class with the business logic, and its Razor pages/components. Razor components stay thin: they call the service, they don't contain calculations.

## Commands

```bash
dotnet tool restore    # once, installs dotnet-ef
dotnet build
dotnet test
dotnet run --project src/JapanManager.Web
dotnet run --project src/JapanManager.Web -- seed    # import seed/seed.local.json into empty tables
dotnet ef database update --project src/JapanManager.Web    # create a new database
```

Make schema changes with `/db-migration <Name>`, which backs up the database before applying the migration.

Run `dotnet build` and `dotnet test` before saying a task is done. Both must pass with no new warnings.

## Domain rules (important — get these right)

### Money and currencies
- Use `decimal` for all amounts. **Never** `double` or `float`.
- Every amount is stored with its currency: a `Money` value (`Amount` + `Currency`), with `Currency` limited to `EUR` and `JPY`.
- In SQLite, amounts are stored as integer minor units (cents, yen) next to their currency. Only `Money` itself and its EF mapping deal with minor units; all other code uses `decimal`.
- JPY has **0 decimal places**; EUR has 2. Round only for display and at conversion, using `MidpointRounding.AwayFromZero`.
- Never add amounts of different currencies directly; convert first, explicitly.

### Exchange rates
- EUR↔JPY rates are fetched automatically from an external API and **stored with their date**, so old entries keep the rate of their day.
- If the API fails, fall back to the most recent stored rate and show its date in the UI. Never crash on a rate fetch, and never make a page wait for one. Only saving a backdated payment may wait briefly, because it stores the rate of its day.
- Budget planning uses a configurable **planning rate** (currently ¥185/€1), separate from the live rate. Keep the two clearly labelled.

### Budget
- Two budgets: the one-off **relocation fund** and a recurring **monthly budget**.
- Expenses can be **planned** (forecast) and later marked **actual**; reports show planned vs actual side by side.
- Recurring expenses (rent, phone, insurance, tuition) generate entries per period; don't duplicate them on re-run.

### Dates and time zones
- Store timestamps in UTC; store calendar dates (deadlines, expense dates) as `DateOnly`.
- Display in the user's time zone (Europe/Lisbon now, Asia/Tokyo after March 2027) — make it a setting, don't hard-code.
- Access "now" through an injectable clock (`TimeProvider`) so tests are deterministic.

### Work hours (student visa)
- Log part-time work hours per job and date.
- Show a weekly total and **warn when it goes over 28 h/week** across all jobs combined. During school long breaks the limit is 8 h/day / 40 h/week (allow marking break periods).
- This is a warning tool, not legal advice — don't present it as authoritative.

### Study log
- Log study sessions (date, minutes, type such as Irodori, Anki, JLPT prep, notes).
- Streak = consecutive days with at least one session. A day with no session breaks the streak; compute from data, don't store the streak.

## Coding conventions

- Nullable reference types on; no `!` null-forgiving operator unless justified in a comment.
- File-scoped namespaces, primary constructors where they help readability.
- Async all the way for DB and HTTP calls; pass `CancellationToken`.
- Use `IHttpClientFactory` for the exchange-rate client.
- Validation in the service layer, not only in the UI.
- Names in English; UI text in English (Japanese labels with romaji are fine where useful).
- No commented-out code; no TODOs without context.

## Testing

- Unit-test all business logic in the feature services: currency conversion and rounding, budget totals, planned vs actual, recurring generation, streak calculation, weekly hour totals and the 28 h warning.
- Use EF Core SQLite in-memory for service tests that need the DB.
- Test names: `Method_Scenario_ExpectedResult`.
- When fixing a bug, add a failing test first.

## Git

- Small commits with clear messages in the imperative, as Conventional Commits with the feature number (`feat(#5): add recurring expense generation`).
- Don't commit the SQLite database file or `bin/`/`obj/`.
- Don't push or rewrite history unless I ask.
