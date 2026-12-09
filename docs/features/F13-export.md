# F13: Export

**Model:** Sonnet 5.5 | **Depends on:** F09, F10, F11, F12 | **Requirements:** 4.11

## Goal

Get all data out of the app in one click, for the Portuguese tax return and as protection against bugs.

## Scope

- Full JSON export
- Expenses as CSV

**Out of scope:** importing the JSON. Restoring uses the SQLite backup (F14).

## Data model

No new tables.

## Rules

**Both:**

- Generated from one consistent read of the database.
- Numbers and dates don't depend on the server's language: decimal point, ISO 8601 dates.
- File names contain the date from `UserClock`.

**JSON:**

- Includes every application table, with a format version and the export time in UTC.
- Money is written as an amount and a currency.
- Enums are written as names, not numbers.
- Never includes login data. F14 adds Identity tables to the same database, so list the exported tables explicitly.
- A test compares that list with the EF model, so a new table can't be forgotten. Login tables are its only exceptions.

**CSV:**

- One row per expense: date, description, category, bucket, status, currency, planned amount, actual amount, variance, rate, actual amount in EUR, actual amount in JPY, payment method, notes.
- Optional date range, with all dates by default.
- `Skipped` entries are excluded.
- UTF-8 with a byte order mark, so Excel shows Japanese text correctly.
- Quote fields that contain commas, quotes or line breaks.
- Prefix text that starts with `=`, `+`, `-`, `@`, a tab or a carriage return with an apostrophe, so a spreadsheet doesn't run it as a formula. Don't do this to numeric columns, where a negative variance is valid.

## UI

- Two buttons in Settings, with a date range for the CSV
- A note that the files contain personal financial data and should be stored safely

Downloads need HTTP endpoints, because a Blazor circuit can't return a file directly. F14 must protect these endpoints with login.

## Tests

- JSON contains every application table and no login tables
- Amounts and Japanese text survive the export
- CSV quoting, formula protection and negative variance
- The output is the same under Portuguese and Japanese cultures
- The date range is inclusive at both ends
- An empty database gives valid files

## Tasks

- [x] Add the JSON export with tests
- [x] Add the CSV export with tests
- [x] Add the endpoints and Settings buttons

## Acceptance criteria

- [x] The CSV opens in Excel with correct columns and Japanese text
- [x] The CSV's 2027 total matches the app's expense list for the same filter
- [x] The JSON row counts match the database
