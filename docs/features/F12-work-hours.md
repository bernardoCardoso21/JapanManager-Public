# F12: Work hours

**Model:** Opus 5.5, then a review window | **Depends on:** F08 | **Requirements:** 4.8

## Goal

Log part-time shifts and get a warning before the student visa limit is exceeded. Needed before the first job, around April 2027.

## Scope

- Jobs and shifts
- Weekly and daily limits, with school break periods
- Monthly and yearly gross income
- Dashboard card

**Out of scope:** night and overtime pay, tax calculation, and creating income entries in the Money section.

## Check before coding

The requirements total hours from Monday to Sunday. The 28-hour limit may instead apply to **any** 7 consecutive days, which is stricter. Check the Immigration Services Agency's own guidance, note the source here, and confirm the result with the user.

Source: the Immigration Services Agency's page for the Student status ([nyuukokukanri07_00003](https://www.moj.go.jp/isa/applications/procedures/nyuukokukanri07_00003.html), checked 9 Dec 2026) only says 「1週について28時間以内（教育機関の長期休業期間にあっては、1日について8時間以内）」. It doesn't say which day a week starts on, and it doesn't give a weekly limit for long breaks.

Decision (confirmed with the user): check only the Monday-Sunday week, as in the requirements. There is no rolling 7-day check. The break weekly limit stays at 40 h by default and can be edited in Settings.

## Data model

- `Job`: Id, Name, HourlyRate (`Money`, JPY), Active
- `Shift`: Id, JobId, Date, StartTime, EndTime, BreakMinutes, HourlyRate (`Money`, JPY), Notes?
- `BreakPeriod`: Id, Name, StartDate, EndDate (inclusive)
- `AppSettings` gains TermWeeklyHourLimit (28), BreakWeeklyHourLimit (40), BreakDailyHourLimit (8) and IncomeTaxThreshold (`Money?`, JPY)

A shift copies the job's hourly rate when created, so a raise doesn't change past pay.

## Rules

**Shifts:**

- An end time earlier than the start time means the shift ends the next day. Equal times are rejected.
- Break minutes must be 0 or more and shorter than the shift.
- Calculate in whole minutes, never in fractional hours.
- Hours after midnight count toward the next day. The requirements don't say when the break was taken, so deduct it from the day with more minutes, or from the first day if they're equal. Deduct any excess from the other day.
- Shifts can't overlap, including across different jobs and past midnight.
- Pay = worked minutes × hourly rate ÷ 60, rounded to whole yen per shift. It belongs to the month of the start date.

**Limits:**

- Always add up all jobs, including inactive ones.
- A 7-day period gets the break limit only if every day is inside a break period. Otherwise the term limit applies, which is the safer choice.
- The daily limit applies only on days inside a break period.
- Break periods can't overlap. Adjacent ones count as continuous.
- Amber from 80% of the limit, red from 100%. Exactly 28 h is red but isn't over the limit, so the text says "Limit reached". Above it says "Over the limit".
- Saving a shift that goes over a limit asks for confirmation first, naming the limit and the resulting total. The app warns and never blocks.
- Editing a shift excludes its old version from the check. A shift crossing Sunday midnight checks both weeks.

**Income:** the year is the calendar year. The threshold marker appears only when one is set. It has no default, because the rules change.

## UI

- `/work`: the selected week with its total and limit, shift list, shift form and income summary
- Show planned future shifts in the weekly total, so the warning comes before the work
- Break periods, limits and the threshold are edited in Settings
- Always visible on the page: "Limits are set in Settings and may change. Check the rules with the Immigration Services Agency."
- The dashboard card appears once a job exists

## Built

- Jobs are managed in `/work/jobs`, linked from `/work`. A job with shifts can't be deleted, only marked inactive. Inactive jobs can't be chosen for new shifts.
- Editing a shift keeps its stored rate unless its job changes. Then the new job's rate is copied.
- A shift ending exactly at midnight counts only on its start day.
- Limits are whole hours: 1 to 168 per week, 1 to 24 per day. The threshold is a whole yen amount, or empty.
- School breaks are added and deleted on the Settings page, without an edit form. To change one, delete it and add it again.
- `/work` shows one week at a time with previous and next buttons. A night shift from the Sunday before is listed in the week where its hours after midnight count.
- The income summary shows one calendar year with a table by month. The threshold appears as a bar and an above/below line.
- The dashboard card shows this week's total, the limit and a status badge, with the disclaimer.
- The confirmation is an inline warning with a "Save anyway" button, like the balances form in Savings.
- `WeekStart` moved from `StudyService` to `DateOnlyExtensions`, because both features use it.
- Migration `AddWorkHours` gives the existing settings row 28, 40 and 8 instead of EF's default 0.

## Seed

None. The work permission task is already in the F02 seed, so don't add it again.

## Tests

- A normal shift, a night shift, breaks and invalid times
- A night shift split over Sunday and Monday, and over a break period's first day
- Two jobs adding up to more than 28 h
- 22.4 h (80%), 28 h exactly, and 28 h plus one minute
- A week fully inside, partly inside and outside a break period, and across two adjacent periods
- Daily limit at 8 h and above, inside and outside a break
- Overlapping shifts in different jobs and across midnight
- Pay rounding, and past pay after a rate change
- Income across month and year ends

## Tasks

- [x] Check the 7-day rule and record the source
- [x] Add the entities, settings, configurations and migration
- [x] Add duration, midnight split and pay with tests
- [x] Add limit checks with tests
- [x] Add the page, confirmation dialog and income summary
- [x] Add settings and the dashboard card

## Acceptance criteria

- [x] A shift that takes the total over the limit asks for confirmation before saving
- [x] Marking a break period changes the limit for full weeks inside it
- [x] The disclaimer is visible wherever a limit is shown on the Work page
