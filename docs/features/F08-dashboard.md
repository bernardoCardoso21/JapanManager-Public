# F08: Dashboard

**Model:** Sonnet 5.5 | **Depends on:** F02, F07 | **Requirements:** 4.9

## Goal

Opening the app shows what matters today.

## Scope

Cards for the features that exist by now:

- Next deadlines (tasks and planned expenses)
- Today: spent vs allowance
- This month: living spending vs budget
- Relocation fund left
- Countdown to departure and class start

**Out of scope:** cards for savings and runway (F09), document expiry (F10), study (F11) and work hours (F12). Each of those features adds its own.

## Data model

No new tables.

## Rules

- The dashboard calls the existing feature services. It never repeats their calculations.
- Deadlines include everything overdue, plus items due from today to today + 7 days. Sort overdue first, then by date.
- Done tasks and paid or skipped expenses are excluded.
- Generate recurring expenses (`RecurringExpenseService.GenerateAsync`) before loading the cards that use expenses.
- If a task and its linked expense are both due, show both. They can have different dates.
- The countdown shows one date at a time: days until departure, then days until class start. It is hidden after both have passed. On the day itself it says "Today". A date that isn't set is skipped, and with neither set the card asks for them.
- An error in one card shows a message in that card and is logged. The other cards still load.
- Use a separate `DbContext` per operation, so cards can load independently.

## UI

- `/` becomes the dashboard, replacing the template home page
- Each card links to its feature page
- Empty states say what to do next, for example "No deadlines in the next 7 days"
- One column at 375 px, and more on wider screens

## Tests

- Deadline boundaries: overdue, today, +7 days and +8 days
- Sorting of mixed tasks and expenses
- Completed, paid and skipped items are excluded
- Countdown before departure, on the day, between the two dates and after class start

## Tasks

- [x] Add the deadline query with tests
- [x] Add the countdown with tests
- [x] Add a shared card component with loading, empty and error states
- [x] Add the cards and layout

## Acceptance criteria

- [x] Every figure matches its feature page
- [x] The dashboard loads in under a second with the seeded data
- [x] An empty database shows helpful empty states and no errors
