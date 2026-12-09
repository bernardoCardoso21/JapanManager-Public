# F02: Tasks

**Model:** Sonnet 5.5 | **Depends on:** F01 | **Requirements:** 4.1, 11 (Tasks)

## Goal

Track the relocation to-dos by section and phase. This is the first feature in real use, with deadlines from 9 Dec 2026.

## Scope

- Task and section management
- Grouping, filters, overdue and due-soon highlighting, progress
- Seed importer, starting with tasks

**Out of scope:** linking a task to an expense (F04), markdown rendering of notes.

## Data model

- `TaskSection`: Id, Name (unique), SortOrder
- `RelocationTask`: Id, Title, SectionId, Phase, Status, Priority, DueDate?, Notes?, Link?, CompletedAt?, CreatedAt

Name the entity `RelocationTask` to avoid clashing with `System.Threading.Tasks.Task`.

Enums: phase (the five in the requirements), status `Todo`/`Doing`/`Waiting`/`Done`, priority `High`/`Medium`/`Low`.

## Rules

- **Overdue:** not done, and due date before today.
- **Due soon:** not done, and due from today to today + 7 days inclusive.
- Moving to `Done` sets `CompletedAt` (UTC). Moving out of `Done` clears it.
- Progress is done tasks ÷ all tasks in the group, ignoring the active filters, rounded down so 100% means everything is done. An empty group shows no percentage.
- Empty groups are listed when no filter is active. With a filter, groups without matches are hidden.
- Title and section are required. Links must be absolute `http` or `https` URLs, which also blocks `javascript:` links.
- A section that still has tasks can't be deleted.
- Within a group, unfinished tasks come first, then by due date with undated last, then by priority, then by title.

## Seed importer

- Reads `seed/seed.local.json` (gitignored). `seed/seed.sample.json` is committed with fictional data in the same format.
- Keep `seed/` outside the web project so the file can't be published with the app.
- Runs only from `dotnet run --project src/JapanManager.Web -- seed`, never on startup.
- The path is the `Seed:Path` setting, relative to the web project.
- An invalid row, unknown section or unknown property imports nothing.
- Each table is filled only if it's empty, in one transaction. Running it again changes nothing.
- Later features extend the same file with their own data.

Create `seed.local.json` from section 11 of the requirements:

- "Arrival admin" means the section "Arrival admin (Japan)".
- Tasks without a phase use phase 1, Pre-departure.
- "+14 days after dorm entry" and "same visit" get no due date. Put the rule in the notes.
- Date ranges use their first day, with the full range in the notes (Aug-Oct 2027 becomes 1 Aug 2027).
- The source gives no priorities. Use `High` for the bold tasks and `Medium` for the rest.

## UI

- `/tasks`: grouped list by section (default) or phase, with status and phase filters
- A checkbox completes a task. Add and edit use one form
- Overdue in red, due soon highlighted, both with a text label as well as colour
- Section management: add, rename, reorder, delete

## Tests

- Overdue and due soon at each boundary: yesterday, today, +7 days, +8 days
- Done tasks are never overdue
- `CompletedAt` is set and cleared
- Progress for mixed, empty and fully done groups
- Deleting a section with tasks is rejected, as are unsafe links
- Importing twice gives the same rows as importing once

## Tasks

- [x] Add the entities, configurations and migration
- [x] Add the task service with tests
- [x] Add the list, filters and form
- [x] Add section management
- [x] Add the importer, the sample file and the local file

## Acceptance criteria

- [x] All tasks from section 11 are imported and correctly grouped
- [x] `git status` doesn't show `seed.local.json`
- [x] A task can be added, edited, completed, reopened and deleted
- [x] The list is usable at 375 px width
