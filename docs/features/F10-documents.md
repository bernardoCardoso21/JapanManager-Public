# F10: Documents

**Model:** Sonnet 5.5 | **Depends on:** F08 | **Requirements:** 4.6

## Goal

Know which documents exist, where they are and when they expire.

## Scope

- Document list with status, dates and location
- Expiry warnings in the dashboard deadlines

**Out of scope:** file uploads. No passport or residence card scans or numbers are stored.

## Data model

`Document`: Id, Name, Category, Status, IssueDate?, ExpiryDate?, Location?, Notes?

- Category: Identity, Visa & Immigration, School, Tax & Finance, Health, Employment, Housing
- Status: `Needed`, `Requested`, `Have`, `Submitted`, `Expired`

## Rules

- Expiry can't be before issue.
- A document is treated as expired when its status is `Expired` or its expiry date is before today. It is still valid on the expiry date itself. The stored status isn't changed automatically.
- Warning levels by days until expiry: 8-30 and 31-90 are notices, and 0-7 is urgent. Beyond 90 there is no warning.
- Only documents in status `Have` or `Submitted` produce expiry warnings. A `Needed` document can't expire.
- Documents past their expiry date stay in the deadlines card until they are renewed or set to `Expired`.
- The deadlines card shows expiries up to 90 days ahead, unlike tasks and expenses, which use 7 days.
- Location is free text. Only absolute `http` and `https` URLs become links, opened with `rel="noopener noreferrer"`.
- A name is required. An expiry date on the issue date is allowed.
- The "expiring" filter shows what the dashboard warns about: `Have` or `Submitted` documents that expire within 90 days or are past their date.

## UI

- `/documents`: grouped by category, with status and "expiring" filters
- Status can be changed directly in the list
- The form has a reminder not to enter document numbers

## Seed

Add the 16 documents listed in 4.6. The requirements give no statuses or dates, so import them as `Needed` and let the user update them.

The 16 are in the gitignored `seed.local.json`, with categories chosen when building. The committed sample has three fictional documents.

## Tests

- Warning level at 91, 90, 31, 30, 8, 7, 0 and −1 days
- Statuses that do and don't produce warnings
- Expiry before issue is rejected
- Unsafe URLs and plain text aren't shown as links
- The dashboard combines expiries with tasks and expenses in the right order

## Tasks

- [x] Add the entity, configuration and migration
- [x] Add the service and warning levels with tests
- [x] Add the page and form
- [x] Add expiries to the deadlines card
- [x] Extend the seed importer

## Acceptance criteria

- [x] A passport expiring in 60 days appears on the dashboard
- [x] Changing its expiry date to a later year removes the warning
- [x] The app offers no way to upload a file
