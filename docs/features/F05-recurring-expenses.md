# F05: Recurring expenses

**Model:** Opus 5.5 | **Depends on:** F04 | **Requirements:** 4.2 (Recurring expenses)

## Goal

Rent, mobile, insurance and similar costs appear as planned expenses each month, exactly once.

## Scope

- Monthly recurring rules
- Generation for the current and next month

**Out of scope:** weekly or yearly rules. Tuition instalments are individual planned expenses from F04.

## Data model

- `RecurringRule`: Id, Description, Amount (`Money`), CategoryId, Bucket, PaymentMethod, DayOfMonth (1-31), StartDate, EndDate?, Active
- `Expense` gains `RecurringRuleId?` and `RecurringMonth?` (first day of the month)
- `ExpenseStatus` gains `Skipped`
- Unique index on `RecurringRuleId` + `RecurringMonth`

## Rules

- Generate any missing `Planned` entries for the current and next month, using `UserClock`.
- The unique index is the real protection against duplicates. If two browser tabs generate at the same time, the second must treat the conflict as "already generated", not as an error.
- `RecurringMonth` is the month the entry was generated for. It doesn't change when the entry's date changes, for example if April's rent is paid on 31 March.
- A day that doesn't exist in a month becomes the last day: 31 becomes 30 April and 28 or 29 February.
- Generate only when the resulting date is between StartDate and EndDate, both inclusive.
- Inactive rules generate nothing.
- Editing a rule affects only entries not yet generated. Say so in the form.
- Deleting a generated entry that is still planned marks it `Skipped`, so it isn't created again. It can be restored to `Planned`. Like any deletion, this clears the link of a task that points to it.
- Deleting a paid entry really deletes it. If it was for the current or next month, it is generated again as `Planned`.
- A skipped entry can't be edited, and can't be deleted while its rule exists.
- `Skipped` entries are excluded from every list, total and forecast by default.
- Deleting a rule keeps its existing expenses and clears their rule link. Keep the index valid when the link is null.
- Months that passed while the app wasn't opened aren't backfilled.

Generation runs when the expense list, the rules page or the Money page loads. F08 adds it to the dashboard. No background job is needed.

## UI

- `/money/recurring`: list of rules with the next scheduled date (even if that entry is already paid, moved or skipped), and a form to add, edit, pause or delete
- Generated expenses carry a "Recurring" badge linking to the rule
- A filter on the expense list shows skipped entries

## Tests

- Generating twice creates no duplicates
- Two contexts generating at the same time leave one entry per rule and month
- Days 29, 30 and 31 in February 2027, February 2028 and April
- Start and end dates in the middle of a month, inclusive at both ends
- Current and next month across a year end
- Skipped, paid and moved entries aren't generated again
- Editing, pausing and deleting a rule leaves existing entries alone

## Tasks

- [x] Add the rule entity, expense fields, unique index and migration
- [x] Add date calculation with tests
- [x] Add generation with tests, including the concurrent case
- [x] Exclude `Skipped` from existing expense queries and totals
- [x] Add the rules page, badge and filter

## Acceptance criteria

- [x] A new rent rule creates this month's and next month's entries, when both dates are in range
- [x] Reloading the page creates nothing more
- [x] A skipped entry stays gone after a reload and can be restored
