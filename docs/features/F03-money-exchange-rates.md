# F03: Money and exchange rates

**Model:** Opus 5.5, then a review window | **Depends on:** F01 | **Requirements:** 4.2 (Currency handling)

## Goal

A money type and rate lookup that every later money feature can rely on.

## Scope

- `Money`, conversion, rounding and formatting
- Daily EUR/JPY rates, stored by date, with fallbacks
- Display currency toggle in the header

**Out of scope:** expenses (F04).

## Data model

- `Money`: exposes `decimal Amount` and `Currency`. Persists as integer minor units plus currency (EUR × 100, JPY × 1).
- `ExchangeRate`: Date (primary key), EurJpy, FetchedAt
- `AppSettings` gains `UseLiveRates` (default true)

A plain value converter can't see the currency when converting the amount. Map `Money` as an EF complex type that stores `MinorUnits` and `Currency`, with `Amount` derived. F04 needs optional `Money` properties, so prove those round-trip here.

## Rules

- A `Money` can't hold more decimals than its currency allows: ¥10.5 and €1.234 are rejected.
- Adding or comparing different currencies throws.
- Conversion takes an explicit rate in JPY per EUR: multiply for EUR to JPY, divide for JPY to EUR. Round once, to the target currency, with `MidpointRounding.AwayFromZero`.
- Totals convert each item with its own rate and then sum, so a total always equals the sum of the displayed items.

**Rate for a date, in order:**

1. The stored rate for that date
2. The latest stored rate before it
3. The planning rate from Settings

If `UseLiveRates` is off, always use the planning rate. Fetching continues, so the history has no gap when it is turned back on. The result always says which source was used and the rate's date.

**Fetching:**

- A `CircuitHandler` fetches in the background each time a browser tab opens the app or reconnects to it. There is no timer. Pages never wait for a fetch. Saving a backdated payment can (F04).
- Each run asks for the range from the newest stored rate to today, which fills in the days when the app was off.
- The ECB publishes no rates on weekends and some holidays. Store the rate under the date the API returns, not the date requested.
- Upsert by date, so repeated fetches don't create duplicates.
- Failures, timeouts and invalid responses are logged and leave stored rates alone.
- Provide a way to fetch a past date or range, because F04 needs rates for backdated expenses.
- Use the Frankfurter v2 API: `https://api.frankfurter.dev/v2/rates?base=EUR&quotes=JPY&providers=ecb&from=<date>&to=<date>`. Without `providers=ecb` it blends many sources and returns weekend rates.

## UI

- EUR/JPY toggle in the header, saved to Settings, updating the current page immediately. It replaces the display currency field on the Settings page
- Pages read the currency from the `DisplayCurrency` cascading parameter
- Settings shows the latest live rate with its date, next to the separately labelled planning rate
- EUR shows 2 decimals and JPY none, with the same format in both time zones

## Tests

- €1 at 185 is ¥185. ¥577,500 at 185 is €3,121.62
- Midpoint rounding for positive and negative amounts
- Invalid precision and mixed-currency addition are rejected
- `Money` and optional `Money` round-trip through SQLite
- Rate lookup: exact date, weekend, before the first stored rate, live rates off
- Client: valid response, HTTP error, timeout, malformed JSON
- Fetching the same date twice leaves one row

Use a stub `HttpMessageHandler`. Tests never call the real API.

## Tasks

- [x] Add `Money`, conversion and formatting with tests
- [x] Add the EF mapping with round-trip tests
- [x] Add `ExchangeRate`, the migration and rate lookup
- [x] Add the Frankfurter client through `IHttpClientFactory`
- [x] Add the background update
- [x] Add the header toggle and rate information in Settings

## Acceptance criteria

- [x] A live rate appears in Settings with its date
- [x] With the network disconnected, the app starts normally and uses the latest stored rate
- [x] The toggle persists after a restart
- [x] No `double` or `float` is used for money or rates
