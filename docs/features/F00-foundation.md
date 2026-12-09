# F00: Foundation

**Model:** Sonnet 5.5 | **Depends on:** nothing | **Requirements:** section 5

## Goal

A clean, tested, buildable base with the agreed layout and a working SQLite database.

## Scope

- Move the projects to `src/JapanManager.Web` and `tests/JapanManager.Tests`
- Global Interactive Server rendering
- EF Core with SQLite
- GitHub Actions build and test
- The `/db-migration` skill

**Out of scope:** entities, deployment, login.

## Current state to fix

- `App.razor` sets no render mode, so interactivity is per page. Only `Counter.razor` is interactive.
- The test project has no reference to the web project and no tests.
- `.gitignore` doesn't exclude database files.
- `.dockerignore` doesn't exclude database files, so `COPY . .` would put real data into the image.

## Rules

- Register `IDbContextFactory<AppDbContext>`, not a scoped `AppDbContext`.
- The connection string comes from configuration. The local default is a gitignored file under `src/JapanManager.Web/App_Data/`.
- The app doesn't apply migrations on startup.
- Entity configuration goes in `IEntityTypeConfiguration<T>` classes under `Data/`.
- Store timestamps as `DateTimeOffset` in UTC. EF's SQLite provider can't order or compare them in queries, so do that in memory after loading.
- Entity IDs are `Guid`, created with `Guid.CreateVersion7()`.

## Tasks

- [x] Move and rename the projects with `git mv`. Update the `.slnx`, `Dockerfile`, `compose.yaml` and root namespaces
- [x] Reference the web project from the test project
- [x] Set `InteractiveServer` on `Routes` and `HeadOutlet` in `App.razor`
- [x] Remove the Counter and Weather pages and their navigation links
- [x] Add `Microsoft.EntityFrameworkCore.Sqlite` and `.Design`, and `dotnet-ef` as a local tool
- [x] Add an empty `AppDbContext`, registered through the factory
- [x] Register `TimeProvider.System`
- [x] Add a test helper that opens an SQLite in-memory database and keeps its connection open for the test
- [x] Ignore `*.db`, `*.db-wal`, `*.db-shm`, `backups/` and `seed/seed.local.json` in both `.gitignore` and `.dockerignore`
- [x] Add `.github/workflows/ci.yml`: restore, build with warnings as errors, test
- [x] Create `.claude/skills/db-migration/SKILL.md` as specified below

## The `/db-migration <Name>` skill

It must only run when the user or the `/feature` workflow calls for a schema change, and do this in order:

1. Build. Stop if the build fails.
2. Add the migration with the given name.
3. Read the generated migration. Stop and ask if it drops or rebuilds a table, drops a column, narrows a type, or adds a required column or unique index to a table that may hold data.
4. Check that the app isn't running, then copy the database to a timestamped folder in `backups/`. Include the `-wal` and `-shm` files if present: recent writes may exist only there. Skip this step only if no database exists yet.
5. Confirm the backup exists and isn't empty before applying the migration.
6. Apply the migration and run the tests.
7. Report the migration, the backup path and how to restore it. Never delete backups.

## Tests

- `AppDbContext` can be created and opened against SQLite in memory.

## Acceptance criteria

- [x] `dotnet build` and `dotnet test` pass from the root with no warnings
- [x] The app starts and shows an interactive home page
- [x] `docker compose build` succeeds, and the image contains no database file
- [x] A test file named `x.db` doesn't appear in `git status`
- [x] `git log --follow` still shows the history of a moved file after commit
- [x] CI is green after the user pushes
