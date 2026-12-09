# F07: Daily tracker

**Model:** Opus 5.5 | **Depends on:** F06 | **Requirements:** 4.4

## Goal

See in seconds how much can still be spent today, and log an expense in three taps. This is the most used screen in Japan.

## Scope

- Daily allowance
- Quick add
- Bar chart of the current month, as the first shared SVG chart

**Out of scope:** offline use.

## Data model

No new tables.

## Rules

Only paid `Living` expenses in categories with `CountsTowardDaily` are included.

`allowance = (month's budget for daily categories − spent this month before today) ÷ days left in the month, including today`

- Calculate with full precision and round only for display.
- Today's spending doesn't change today's allowance. It affects tomorrow's.
- If the result is negative, show an allowance of 0 and how much the month is overspent, including today's spending.
- If no daily category has a budget, show "Set a budget" instead of 0. A budget of 0 counts as a budget.
- Spending in a daily category without its own budget still counts.
- Colour: green up to 100% of the allowance, amber up to 120%, red above. With an allowance of 0, any spending is red. The comparison uses the unrounded allowance.
- "Today" and the month come from `UserClock`.
- Conversion follows F06: snapshots for spending, planning rate for budgets. All figures are in the display currency.

**Quick add:**

- Creates a paid `Living` expense dated today, with a rate snapshot.
- The currency defaults to JPY from the departure date and EUR before it, or if no date is set. It can be changed.
- Tapping a category selects it, and Save stores the expense.
- The note becomes the description, which defaults to the category name.
- The payment method defaults to the one of the latest paid `Living` expense in a daily category, or cash if there is none.
- Saving clears the amount, category and note, and returns focus to the amount. The currency and payment method stay. A double tap must not save twice.

## UI

- `/money/daily`: quick add on top, then today's figures, then the chart
- Daily categories are large buttons. The amount field opens the numeric keypad on a phone
- One bar per day, with today's allowance as a reference line. Every bar has an accessible label with its date and amount
- Show the reference values from the requirements: food ¥2,000 and transport ¥800 per day
- The chart component takes generic points, because F11 reuses it

## Tests

- April 2027, daily budget of ¥100,120, nothing spent: ¥3,337 on 1 April
- Spending before today lowers the allowance, and spending today doesn't
- The last day of the month divides by 1
- Overspent month and missing budget
- Colour at exactly 100% and 120%, and just above each
- Planned, skipped, relocation and non-daily expenses are excluded
- The same instant in Lisbon and Tokyo can belong to different months
- The quick-add currency the day before departure and on the day

## Tasks

- [x] Add the allowance calculation with tests
- [x] Add daily totals for the month
- [x] Add quick add
- [x] Add the SVG bar chart component
- [x] Add the page and its navigation link

## Acceptance criteria

- [x] Logging an expense takes at most three taps plus typing the amount
- [x] Today's total and bar update immediately after saving
- [x] The whole flow works at 375 px width without horizontal scrolling
