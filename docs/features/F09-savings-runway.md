# F09: Savings and runway

**Model:** Sonnet 5.5 | **Depends on:** F06, F08 | **Requirements:** 4.3 (Runway), 4.5, 11 (Other seeds)

## Goal

See total savings, progress toward the goal, and how many months the money lasts.

## Scope

- Accounts and manual balance snapshots
- Savings goal
- Line chart over time
- Runway
- Savings and runway cards on the dashboard

**Out of scope:** bank sync and investment performance.

## Data model

- `Account`: Id, Name, Currency, Type (`Cash`/`Investment`), Active
- `BalanceSnapshot`: Id, AccountId, Date, Balance (`Money`). Unique on account + date
- `SavingsGoal`: Id, Name, Target (`Money`), TargetDate

## Rules

**Savings:**

- The total on a date is each account's latest snapshot at or before that date. Accounts with no snapshot by then are left out.
- The current total includes active accounts only. The chart keeps inactive accounts, so closing one doesn't rewrite history. Record a final balance of 0 when closing an account.
- Balances may be 0 or negative. A snapshot's currency must match its account.
- Saving a second snapshot for the same account and date replaces the first, after confirmation.
- An account's currency can't change once it has snapshots.
- The current total converts at the latest available rate. Chart points use the rate for their own date. Show the source and date of the rate.
- Goal progress is the current total ÷ target. Allow more than 100%. The percentage is rounded down.
- There is one savings goal, edited on the page.
- Balances can't be dated in the future.
- Account names are unique. Accounts are closed and reopened, never deleted. Closing one whose last balance isn't 0 asks first.
- Saving a balance never fetches a rate. A date before the first stored rate uses the planning rate, and the chart point says so.

**Runway:** `current savings ÷ average monthly spending`

- The average uses paid `Living` expenses of the last 3 full calendar months, excluding the current one.
- With fewer than 3 full months of data, use the sum of this month's budgets. Data is sufficient when the first paid `Living` expense is dated on or before the first day of that 3-month period.
- The card says whether the figure is based on spending or budgets.
- If the average is 0, show "Not enough data" and never divide by zero.
- If savings are 0 or less, the runway is 0.
- Round down to one decimal, so the figure is never optimistic.
- Computed in yen, so the figure doesn't change with the display currency.
- With no balance in any active account, the card asks for balances instead.

## UI

- `/money/savings`: total, goal, chart and accounts with their latest balance and its date
- "Update balances" enters a snapshot for all active accounts in one form. Fields start empty, show the last balance, and empty ones are skipped
- The SVG line chart component has accessible labels

## Seed

Add accounts and the goal from section 11. Wise becomes two accounts, one EUR and one JPY, because an account has a single currency. Balances aren't in the requirements, so the user enters them.

## Tests

- Total with mixed currencies, missing snapshots and inactive accounts
- Latest snapshot on, before and after the date
- Goal progress below, at and above 100%
- Runway from spending and from budgets, with no data, and with savings of 0
- The current month is excluded from the average, including across a year end
- Relocation, planned and skipped expenses are excluded

## Tasks

- [x] Add the entities, configurations and migration
- [x] Add savings totals with tests
- [x] Add the runway calculation with tests
- [x] Add the page, batch balance form and line chart
- [x] Add the dashboard cards
- [x] Extend the seed importer

## Acceptance criteria

- [x] Balances for all accounts can be updated in one save
- [x] Progress toward €40,000 by 28 Feb 2027 is visible
- [x] The dashboard runway states what it is based on
