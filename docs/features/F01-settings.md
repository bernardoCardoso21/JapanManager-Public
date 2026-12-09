# F01: Settings and clock

**Model:** Sonnet 5.5 | **Depends on:** F00 | **Requirements:** 2, 4.10

## Goal

One place for personal settings, and one correct answer to "what day is it today?".

## Scope

- Settings page
- `UserClock`
- Navigation shell

**Out of scope:** settings that belong to later features. Live rates come in F03, categories in F04, the study goal in F11, and work limits and break periods in F12. Each adds its own fields to this page.

## Data model

`AppSettings` (single row):

| Field | Type | Default |
|---|---|---|
| TimeZoneId | string | `Europe/Lisbon` |
| DisplayCurrency | enum `EUR`/`JPY` | `EUR` |
| PlanningRateEurJpy | decimal | 185 |
| DepartureDate | DateOnly? | 17 Mar 2027 |
| ClassStartDate | DateOnly? | 5 Apr 2027 |
| CourseEndDate | DateOnly? | 31 Mar 2029 |

The requirements give the course end only as March 2029, so the default is the last day of that month.

## Rules

- `UserClock` combines `TimeProvider` with `TimeZoneId` and returns today as a `DateOnly` from `GetTodayAsync`, reading the time zone on each call. No other code may call `DateTime.Now`, `DateTime.Today` or `DateOnly.FromDateTime(DateTime...)`. The only exception is `ExchangeRateService`, which uses the UTC date from `TimeProvider` to decide which rates to fetch.
- Only `Europe/Lisbon` and `Asia/Tokyo` are accepted.
- The planning rate must be greater than 0. Store it exactly: convert it to a string or a scaled integer, not a floating-point column.
- Class start can't be before departure, and course end can't be before class start.
- There is always exactly one settings row. Reading settings creates it with defaults if it's missing. It has a fixed ID instead of `Guid.CreateVersion7()`, so a second row is impossible.
- Changing the time zone changes "today" straight away. Stored dates never shift.

## UI

- `/settings`: grouped form with inline validation and a saved message.
- Label the planning rate "Planning rate", with a hint that it isn't the live rate.
- The sidebar shows only sections that exist. Each feature adds its own link.

## Tests

- Today at 15:30 UTC on 1 Apr 2027 is 1 Apr in Lisbon and 2 Apr in Tokyo
- Today around midnight in Lisbon, before and after daylight saving starts on 28 Mar 2027
- Settings are created once, even when read twice
- Invalid time zone, non-positive rate and dates out of order are rejected

## Tasks

- [x] Add the `AppSettings` entity, configuration and migration
- [x] Add the settings service with validation
- [x] Add `UserClock`
- [x] Add the settings page and navigation shell

## Acceptance criteria

- [x] Settings survive an app restart
- [x] Switching to `Asia/Tokyo` changes the displayed "today" when the dates differ
- [x] Invalid input shows a message and saves nothing
