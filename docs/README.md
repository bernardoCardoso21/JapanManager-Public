# JapanManager documentation

- [features/](features): one doc per feature, with the rules, tests and acceptance criteria needed to build it
- [../.claude/CLAUDE.md](../.claude/CLAUDE.md): how to build it

When they disagree: `CLAUDE.md` first, then the feature doc, then the requirements.

The original requirements document is private and not part of this repository. Feature docs cite its section numbers; their rules are self-contained.

## Features and status

This table is the only place feature status is tracked. Values: `Not started`, `In progress`, `Done`.

| # | Feature | Depends on | Model | Windows | Target | Status |
|---|---|---|---|---|---|---|
| F00 | [Foundation](features/F00-foundation.md) | - | Sonnet 5.5 | 1 | 8 Dec 2026 | Done |
| F01 | [Settings and clock](features/F01-settings.md) | F00 | Sonnet 5.5 | 1 | 8 Dec 2026 | Done |
| F02 | [Tasks](features/F02-tasks.md) | F01 | Sonnet 5.5 | 1 | 9 Dec 2026 | Done |
| F03 | [Money and exchange rates](features/F03-money-exchange-rates.md) | F01 | Opus 5.5 | 1 + review | 14 Dec 2026 | Done |
| F04 | [Expenses](features/F04-expenses.md) | F02, F03 | Opus 5.5 | 1 | 18 Dec 2026 | Done |
| F05 | [Recurring expenses](features/F05-recurring-expenses.md) | F04 | Opus 5.5 | 1 | 22 Dec 2026 | Done |
| F06 | [Budgets](features/F06-budgets.md) | F04, F05 | Opus 5.5 | 1 + review | 4 Jan 2027 | Done |
| F07 | [Daily tracker](features/F07-daily-tracker.md) | F06 | Opus 5.5 | 1 | 8 Jan 2027 | Done |
| F08 | [Dashboard](features/F08-dashboard.md) | F02, F07 | Sonnet 5.5 | 1 | 15 Jan 2027 | Done |
| F09 | [Savings and runway](features/F09-savings-runway.md) | F06, F08 | Sonnet 5.5 | 1 | 22 Jan 2027 | Done |
| F10 | [Documents](features/F10-documents.md) | F08 | Sonnet 5.5 | 1 | 26 Jan 2027 | Done |
| F11 | [Japanese study](features/F11-study.md) | F08 | Sonnet 5.5 | 1 | 31 Jan 2027 | Done |
| F12 | [Work hours](features/F12-work-hours.md) | F08 | Opus 5.5 | 1 + review | 10 Feb 2027 | Done |
| F13 | [Export](features/F13-export.md) | F09, F10, F11, F12 | Sonnet 5.5 | 1 | 15 Feb 2027 | Done |
| F14 | [Login and deployment](features/F14-login-deployment.md) | F13 | Opus 5.5 | 1 + review | 28 Feb 2027 | Done |
| F15 | [Polish](features/F15-polish.md) | F14 | Sonnet 5.5 | 1 | 10 Mar 2027 | In progress |

About 20 context windows: 16 to build and 4 to review. F09-F12 can be reordered, but build them one at a time because each adds a migration and a dashboard card.

## Building a feature

1. Start a fresh session and pick the model from the table with `/model`.
2. Run `/feature F00` (with the feature's number). The workflow lives in [.claude/skills/feature/SKILL.md](../.claude/skills/feature/SKILL.md).
3. Review the result and commit it.
4. After F03, F06, F12 and F14, open a fresh Opus 5.5 session and run `/code-review high` on the feature's commits.

For F14, also run `/security-review` before committing, because it checks pending changes.

If a feature outgrows its window, get to a green build, leave it `In progress`, tick the finished tasks in its doc and run the same command in a new session.

Schema changes go through `/db-migration <Name>`, which backs up the database first.

## Decisions

| Topic | Decision |
|---|---|
| Stack | Blazor Interactive Server, EF Core and SQLite. No React, REST API, Postgres or NodaTime |
| Hosting and login | Local only: Docker Desktop on one PC, port bound to 127.0.0.1, behind a single-account login (F14). No public hosting |
| Money | Decimal amounts in C#, integer minor units in SQLite, always with a currency |
| Expense rates | Saved automatically when an expense is paid. No manual override per expense, unlike the requirements |
| Database access | `IDbContextFactory<AppDbContext>` with one short-lived context per operation, because Blazor circuits are long-lived |
| Migrations | Applied explicitly, never on app startup, so a backup always comes first |
| Time | `TimeProvider`, plus `UserClock` for "today" in the time zone from Settings |
| Charts | Small SVG Razor components, no chart library |
| Documents | Links only, no file uploads |
| Personal data | Real seed data lives in a gitignored file. Only a fictional sample is committed |

Approved packages: `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Design`, `Microsoft.AspNetCore.Identity.EntityFrameworkCore` (F14), `Microsoft.AspNetCore.Mvc.Testing` (tests only, F14). Anything else needs approval first.

## Deferred

Not in v1, in addition to section 13 of the requirements:

- Markdown rendering in task notes (plain text with line breaks instead)
- Study heatmap
- Restoring from the JSON export (restore uses the SQLite backup)
- Playwright tests, unless approved in F15
