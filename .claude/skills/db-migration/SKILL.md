---
name: db-migration
description: Add and apply an EF Core migration with a database backup first. Use only when the user or the /feature workflow calls for a schema change.
argument-hint: <Name>
---

# Migration $ARGUMENTS

Run only when the user or the `/feature` workflow calls for a schema change. If no name was given, ask for one. Run the commands from the repository root, in this order, and stop at the first failure.

## 1. Build

`dotnet tool restore`, then `dotnet build`. Stop if the build fails.

## 2. Add the migration

`dotnet ef migrations add <Name> --project src/JapanManager.Web --output-dir Data/Migrations`

## 3. Review it

Read the generated migration. Stop and ask before going on if it:

- drops or rebuilds a table (SQLite rebuilds a table for many column changes)
- drops a column
- narrows a type
- adds a required column or a unique index to a table that may hold data

## 4. Back up the database

1. Find the database file from `ConnectionStrings:Default`, including user-secrets and the `ConnectionStrings__Default` environment variable. The default is `src/JapanManager.Web/App_Data/japanmanager.db`.
2. Check that the app isn't running. If it is, ask the user to stop it.
3. Copy the database to `backups/<yyyyMMdd-HHmmss>/`, together with its `-wal` and `-shm` files if present: recent writes may exist only there.

Skip this step only if no database exists yet.

## 5. Confirm the backup

Check that the copy exists and isn't empty. Don't apply the migration otherwise.

## 6. Apply and test

`dotnet ef database update --project src/JapanManager.Web`, then `dotnet test`.

## 7. Report

- the migration name and what it changes
- the backup path
- how to restore: stop the app, delete the database and its `-wal` and `-shm` files, copy the backup files back, and remove the new migration with `dotnet ef migrations remove --project src/JapanManager.Web` if it shouldn't be applied again

Never delete backups.
