# F06: Budgets

**Model:** Opus 5.5, then a review window | **Depends on:** F04, F05 | **Requirements:** 4.3 (A and B), 11 (Monthly living budget)

## Goal

Show what is left of the relocation fund, and how each month's living costs compare with their budget.

## Scope

- Relocation fund
- Monthly budget per category, with carry-forward and history

**Out of scope:** daily allowance (F07), runway (F09).

## Data model

- `RelocationFund` (single row): StartingAmount (`Money`)
- `MonthlyBudget`: Id, CategoryId, Month (first day), Amount (`Money`), Reason?, CreatedAt. Unique on category + month
- `MonthlyBudgetChange`: Id, CategoryId, Month, OldAmount (`Money?`), NewAmount (`Money`), Reason?, ChangedAt

## Rules

**Relocation fund** (bucket `Relocation` only, in the display currency):

- Planned total = planned amounts of every expense that had one, paid or not, at the planning rate
- Paid so far = actual amounts of paid expenses
- Remaining planned = planned amounts of unpaid expenses
- Fund left = starting amount − paid so far − remaining planned

The starting amount must be the fund *before* any recorded relocation expense. Otherwise costs already paid, such as the CoE fee, are subtracted twice. Say this in the form. Until it is set, the page shows the other totals and asks for it.

**Monthly budget** (bucket `Living` only):

- The budget for a month is the latest entry at or before that month. Don't copy rows forward.
- Saving a budget changes that month and later months, until the next entry.
- An amount of 0 is a valid budget and ends the carry-forward of an earlier amount.
- Spent = paid expenses dated in the month. Planned = unpaid expenses dated in the month.
- Remaining = budget − spent − planned. Show spent and planned separately.
- The bar is based on spent ÷ budget: amber from 80%, red from 100%. The displayed percentage is rounded down, so it never reads 100% too early.
- A category is compared in its budget's own currency, so its bar doesn't change with the display currency. Month totals and categories without a budget use the display currency.
- With a budget of 0, any spending is red and no percentage is shown.
- A category with spending but no budget still appears, marked "No budget".
- Every change adds a history row, with an optional reason. Its old amount is the one that applied to that month before, including a carried-forward one.
- Saving the same amount and reason again for the same month does nothing. Saving a carried-forward amount for a later month adds an entry, so later changes to earlier months don't affect it.
- The reason belongs to its entry. It can be changed or cleared without changing the amount, which also adds a history row.
- A category with a budget can't be deleted, so that its history is kept.

**Conversion:** paid expenses use their snapshot. Planned expenses, budgets and the starting amount use the planning rate, and the page says so.

## UI

- `/money`: fund summary and the selected month's budget, with previous and next month. Loading it also generates recurring expenses
- Categories with no budget and no expenses in the month are listed below, to set their first budget
- Edit a category's amount and reason in place. History is available per category
- Each bar also shows its numbers, so colour isn't the only signal

## Seed

Add the April 2027 budget from section 11. NHI maps to Health & Insurance, Mobile to Mobile & Internet, and Pension to Pension & Tax with 0. Housing has no amount yet, so skip it. Put the pension contingency in the reason.

The starting fund isn't seeded. The €40,000 in section 11 is also the savings goal, so the real amount is entered on the page.

## Tests

- Fund totals with planned, paid and unplanned expenses in both currencies
- Living expenses never affect the fund, and relocation expenses never affect monthly budgets
- Carry-forward: before the first entry, the same month, later months and after a change
- A budget of 0, and spending with no budget
- 79.99%, 80%, 99.99% and 100%
- Skipped expenses are excluded
- The seeded budget totals ¥125,120

## Tasks

- [x] Add the entities, configurations and migration
- [x] Add the fund calculation with tests
- [x] Add budget lookup and monthly totals with tests
- [x] Add change history
- [x] Add the Money page
- [x] Extend the seed importer

## Acceptance criteria

- [x] Adding a planned or paid expense updates the page without a manual refresh of the data
- [x] A budget changed in May leaves April as it was
- [x] Figures match a hand calculation of the seeded data
