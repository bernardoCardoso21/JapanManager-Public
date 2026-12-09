# F04: Expenses

**Model:** Opus 5.5 | **Depends on:** F02, F03 | **Requirements:** 4.1 (linked expense), 4.2, 11 (Planned expenses)

## Goal

Record planned and paid expenses in EUR or JPY, with history that doesn't change when rates move.

## Scope

- Categories and expenses
- Planned, paid and variance
- Automatic rate snapshots
- Linking a task to a planned expense

**Out of scope:** recurring rules (F05), budgets (F06), quick add (F07), manual rates per expense.

## Data model

- `Category`: Id, Name (unique), CountsTowardDaily, SortOrder
- `Expense`: Id, Date, Description, CategoryId, Bucket (`Relocation`/`Living`), Status (`Planned`/`Paid`), Planned (`Money?`), Actual (`Money?`), PaymentMethod?, RateEurJpy?, Notes?, CreatedAt
- `RelocationTask` gains `PlannedExpenseId?`

This replaces the single amount in the requirements' draft model, so planned and actual can't be confused.

## Rules

- `Planned` requires a planned amount and has no actual amount. `Paid` requires an actual amount and a payment method.
- A paid expense can't be dated after today.
- An unplanned expense is created as `Paid` with no planned amount, and has no variance.
- Planned and actual use the same currency. Variance is actual − planned, so positive means overspent.
- Amounts must be greater than 0. Refunds aren't supported in v1.
- Marking as paid sets the actual amount and changes the date to the payment date.
- A planned expense dated before today shows as "Overdue / confirm".
- IC card top-ups are transfers and aren't logged. Show this as a hint next to the IC card method.

**Rates:**

- A planned expense stores no rate. It converts at the planning rate, since no real rate exists for a future date.
- A paid expense stores a snapshot for its payment date. Later rate changes never alter it.
- Changing a paid expense's date takes a new snapshot. Other edits keep it.
- Changing a paid expense back to planned clears its actual amount and snapshot.
- If a backdated expense has no stored rate for its date, try to fetch it. If that fails, use the F03 fallback. Saving never fails because of a rate.
- Snapshots are taken automatically when saving. Only a payment dated before today (UTC) with no stored rate for its date waits for a fetch, for at most 10 seconds. Expenses have no rate field and don't show where the rate came from.

**Linked tasks:**

- Completing a task linked to an unpaid expense asks "Mark the expense as paid?" with the planned amount prefilled.
- Accepting updates both in one transaction. Declining completes only the task.
- Deleting a linked expense clears the link and keeps the task.

**Categories:** a category in use can't be deleted. Food, Transport, Shopping & Household and Misc count toward daily by default.

## UI

- `/money/expenses`: list with date range, bucket, status and category filters, plus totals for the current filter
- Planned and paid totals are always separate
- Each row shows the original amount, with the display currency amount when different
- Category management, reachable from Settings

## Seed

Add categories and planned expenses from section 11 to the importer.

- Month-only dates use the first of the month. The September 2026 CoE fee is `Paid`.
- Skip the housing deposit, which has no amount yet.
- Link the first and second tuition tasks to their expenses. The expense row names the task by title, so the link also works when the tasks were imported earlier.

## Tests

- Status and amount combinations, valid and invalid
- Variance: over, under, equal and unplanned
- A snapshot doesn't change after a newer rate is stored
- Changing the date takes a new snapshot, and other edits keep it
- A backdated expense fetches a missing rate, and still saves when the fetch fails
- Filtered totals with mixed currencies
- Task completion with the expense accepted and declined
- Deleting a linked expense, and deleting a category in use

## Tasks

- [x] Add the entities, configurations and migration
- [x] Add the category and expense services with tests
- [x] Add mark as paid and snapshots
- [x] Add the expense list and form
- [x] Add the task link and prompt
- [x] Extend the seed importer

## Acceptance criteria

- [x] School fees and the flight show as planned, and not as spent
- [x] Marking one as paid shows the variance
- [x] Changing the planning rate affects planned totals only
- [x] Completing the tuition task can mark its expense as paid
