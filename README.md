# JapanManager

A personal web app for planning a move abroad and keeping on top of life after it: relocation tasks, a EUR/JPY budget and expense tracker, savings and runway, documents with expiry dates, Japanese study streaks and part-time work hours against a weekly limit.

It is built for one user and one machine, on purpose. The aim is a small codebase with clear business rules and good tests, not a platform.

![Dashboard with the departure countdown](docs/screenshots/dashboard.jpg)

![Tasks grouped by section, with collapsible groups](docs/screenshots/tasks.jpg)

![Money: relocation fund and monthly budget](docs/screenshots/money.jpg)

![Expenses, planned and paid](docs/screenshots/expenses.jpg)

The screenshots use the fictional data in `seed/seed.sample.json`.

## Features

- **Tasks** by section and phase, with due dates, collapsible groups and links to planned expenses
- **Money**: a one-off relocation fund and a monthly budget, planned versus actual, in EUR and JPY
- **Expenses**, a daily spending tracker and recurring expenses that generate entries per period without duplicates
- **Exchange rates** fetched automatically and stored with their date, with a separate planning rate for budgets
- **Savings and runway**: accounts, balances, a savings goal and how long the money lasts
- **Documents** as links, with expiry reminders
- **Japanese study** log with streaks computed from the data
- **Work hours** with weekly totals and a warning above the limit (a reminder, not legal advice)
- **Dashboard**, JSON export, and a single-account login

## Architecture

- .NET 10, Blazor Web App with Interactive Server rendering, Bootstrap from the template
- EF Core with SQLite: one file to back up
- One folder per feature under `src/JapanManager.Web/Features` (entities, a service with the business logic, Razor pages). Components stay thin and call the service.
- Cross-cutting code in `Services/` (money, exchange rates, clock, seed importer, backups) and `Data/` (DbContext, mappings, migrations)
- No microservices, CQRS, mediator or generic repositories. An abstraction is added only when there is a second real use for it.

Rules worth knowing:

- Amounts are `decimal` in code and integer minor units in SQLite, always stored with a currency. Different currencies are never added without an explicit conversion.
- Timestamps are UTC, calendar dates are `DateOnly`, and "now" comes from an injectable `TimeProvider`, so tests are deterministic.
- Migrations are applied explicitly, never on startup, so a backup always comes first.
- Authentication is ASP.NET Core Identity with a single account. The app is meant to run locally, bound to `127.0.0.1`.

More detail is in [docs/](docs/): the [feature list and decisions](docs/README.md) and the [operations guide](docs/operations.md).

## Run it with sample data

You need the .NET 10 SDK. From the repository root:

```bash
dotnet tool restore
dotnet build
```

Use a throwaway database and the fictional sample data. Bash:

```bash
export ASPNETCORE_ENVIRONMENT=Development
export ConnectionStrings__Default="Data Source=App_Data/sample.db"
export Seed__Path="../../seed/seed.sample.json"
dotnet run --project src/JapanManager.Web -- migrate
dotnet run --project src/JapanManager.Web -- seed
dotnet run --project src/JapanManager.Web -- create-account
dotnet run --project src/JapanManager.Web
```

PowerShell:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ConnectionStrings__Default = "Data Source=App_Data/sample.db"
$env:Seed__Path = "../../seed/seed.sample.json"
dotnet run --project src/JapanManager.Web -- migrate
dotnet run --project src/JapanManager.Web -- seed
dotnet run --project src/JapanManager.Web -- create-account
dotnet run --project src/JapanManager.Web
```

`create-account` asks for a user name and a password at a hidden prompt. Open the URL that `dotnet run` prints and sign in.

To use your own data, copy the sample to `seed/seed.local.json` (gitignored), edit it and run `seed` without setting `Seed__Path`.

To run it in Docker Desktop with daily backups, see [docs/operations.md](docs/operations.md).

## Test

```bash
dotnet test
```

The tests cover the business logic in the feature services: currency conversion and rounding, budget totals, planned versus actual, recurring generation, streaks, weekly hours and the warning limit, login and export. Service tests use EF Core with in-memory SQLite. CI builds with warnings as errors and runs the tests on every push.

## Status

Built feature by feature: see the status table in [docs/README.md](docs/README.md). It is a personal tool, not a product, so there is no multi-user support, and sharing the app over the internet is out of scope.
