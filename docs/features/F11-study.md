# F11: Japanese study

**Model:** Sonnet 5.5 | **Depends on:** F08 | **Requirements:** 4.7

## Goal

Log study every day in a few seconds and keep the streak visible.

## Scope

- Study log and editable activity types
- Current and longest streak
- Weekly goal
- Two charts and a dashboard card

**Out of scope:** heatmap, flashcards and Anki import.

## Data model

- `StudyActivity`: Id, Name (unique), SortOrder
- `StudyLog`: Id, Date, Minutes, ActivityId, Notes?
- `AppSettings` gains `WeeklyStudyGoalMinutes?`

## Rules

- Minutes are from 1 to 1,440. Dates can't be after today.
- Several logs on one day are allowed and count as one streak day.
- Streaks are calculated from the logs and never stored.
- **Current streak:** consecutive days with a log, ending today. If today has no log yet, count back from yesterday, because the day isn't over. If yesterday has none either, the streak is 0.
- **Longest streak:** the longest run in all logs, including the current one.
- Adding a log for a missed day repairs the streak.
- Weeks run from Monday to Sunday.
- Without a weekly goal, show the minutes and hide the ring. The ring stops at 100%, but the text shows the real percentage.
- An activity in use can't be deleted.
- Dates are calendar dates, so changing the time zone doesn't move existing logs. Flying from Lisbon to Tokyo can skip a calendar day, and that day can be logged like any other.

## UI

- `/study`: quick log on top (minutes, activity, date defaulting to today), then streaks, week ring, charts and history
- Minutes per day for the last 30 days, reusing the F07 bar chart, with empty days at 0
- Minutes by activity type for the same 30 days
- Activity names may be in Japanese with rōmaji

## Built

- The weekly goal is set in Settings, 1 to 10,080 minutes or empty.
- Activity types are managed in `/study/activities`, linked from `/study` and Settings.
- Minutes by activity is a list of horizontal bars rather than a column chart, because nine names don't fit on the axis.
- History shows the last 30 days, with a "Show all sessions" button. Logs can be edited and deleted.
- Activity types come from a `studyActivities` list in the seed file, imported only into an empty table. Logs are not seeded.

## Seed

Add the activity types from 4.7, plus Irodori from `CLAUDE.md`.

## Tests

- No logs, today only, yesterday only, and a last log two days ago
- Several logs on one day
- A gap, then the gap filled
- Longest streak in the past and in progress, across month and year ends
- Weekly total on Monday and Sunday boundaries
- The same instant in Lisbon and Tokyo gives a different "today"
- Goal missing, partly met and exceeded

## Tasks

- [x] Add the entities, setting, configurations and migration
- [x] Add the streak calculation with tests
- [x] Add weekly and 30-day totals with tests
- [x] Add the page, ring and charts
- [x] Add activity management and the goal setting
- [x] Add the dashboard card and extend the seed importer

## Acceptance criteria

- [x] Logging a session updates the streak and charts immediately
- [x] The streak still shows in the morning, before today's session
- [x] The dashboard shows the streak and this week's minutes
