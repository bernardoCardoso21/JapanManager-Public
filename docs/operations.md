# Operations

How to run JapanManager in Docker Desktop on this PC, and how to back it up and restore it. Run every command from the repository root. They work in PowerShell and Git Bash. In Git Bash, put `MSYS_NO_PATHCONV=1` before commands that contain `/app/...` paths.

## Where things live

| What | Where |
|---|---|
| App | `http://localhost:8080`, bound to `127.0.0.1`, so other devices can't reach it |
| Database | `japanmanager.db` in the Docker volume `japanmanager_data`, mounted at `/app/App_Data` |
| Login keys (Data Protection) | `keys/` in the same volume. Without them, everyone is signed out |
| Daily backups | `backups/docker/` in the repository folder (gitignored), mounted at `/app/backups` |

The database is in a named volume, not a Windows folder, because SQLite locking can fail on Windows bind mounts.

## First run

```powershell
docker compose build
docker compose run --rm web migrate
docker compose run --rm -it web create-account
docker compose up -d
```

Run `migrate` before `up`: the app writes its first daily backup as soon as it starts, and without the schema that backup would be an empty database.

`create-account` asks for a user name and then the password twice, without showing it. The command refuses to run if an account already exists, and never takes the password as an argument, so it can't end up in shell history.

Day to day, run `./start.ps1` instead of `docker compose up -d`: it opens `http://localhost:8080` in the browser straight away and starts the app. The page may not load until the app has finished starting; refresh after a few seconds.

Check that it runs: `curl http://localhost:8080/health` answers `Healthy`.

## Updating the app

```powershell
docker compose build
docker compose stop web
docker compose run --rm web migrate
docker compose up -d
```

The old app is stopped before `migrate` and the new one starts after it, so no code runs against a schema it wasn't built for. If `migrate` fails, fix it or restore its backup before running `up`. `migrate` backs up the database to `backups/docker/pre-migrate-<UTC time>.db` before it applies anything, and does nothing when the schema is up to date. Migrations never run on startup.

## Forgotten password or locked account

After 5 wrong passwords the account is locked for 15 minutes. To set a new password and clear the lockout at once:

```powershell
docker compose run --rm -it web reset-password
```

There is no email recovery, so this is the only way back in.

Resetting the password, or logging out, ends every other session: open tabs go back to the login page within a minute.

## Backups

- The app checks every hour and, if today's file doesn't exist yet, writes `backups/docker/japanmanager-<UTC date>.db` with `VACUUM INTO`, which gives a consistent copy while the app runs. It writes to a `.partial` file first and renames it when the copy is complete, so a failed copy is retried at the next check.
- It keeps the newest 14 daily files and deletes older ones. It never deletes `pre-migrate-*` files.
- The files are plain SQLite databases on the Windows disk, so they survive deleting the container or the volume. Copy them to another disk or cloud folder now and then: they are still on this PC.
- A backup doesn't include the login keys. After a restore you sign in again.

The JSON export in Settings is a readable copy of the data, but it can't be restored. Restore uses these SQLite files.

## Restore

1. Copy the backup you want to `backups/docker/` if it isn't there already, for example `japanmanager-20270210.db`.
2. Stop the app, replace the database and remove its WAL files, so that no old writes are replayed on top. Then migrate, in case the backup is older than the app's schema, and only then start the app:

   ```powershell
   docker compose stop web
   docker compose run --rm --no-deps --entrypoint sh web -c "rm -f /app/App_Data/japanmanager.db-wal /app/App_Data/japanmanager.db-shm && cp /app/backups/japanmanager-20270210.db /app/App_Data/japanmanager.db"
   docker compose run --rm web migrate
   docker compose start web
   ```

3. Check `http://localhost:8080/health`, sign in, and look at recent entries.

### Testing a restore without touching the real data

Use a separate compose project. It gets its own volume (`jm-restore_data`), but shares `backups/docker/`, so its daily backups are turned off: otherwise it would write today's file from the old data, and the real app would skip its own backup that day.

```powershell
docker compose stop
docker compose -p jm-restore run --rm --no-deps --entrypoint sh web -c "cp /app/backups/japanmanager-20270210.db /app/App_Data/japanmanager.db"
docker compose -p jm-restore run --rm --service-ports -e Backup__Enabled=false web
# sign in at http://localhost:8080 and check the data, then press Ctrl+C and:
docker compose -p jm-restore down -v
docker compose start
```

Tested on 9 Dec 2026 with fictional data: all 29 tables had the same row counts after the restore, and the account from the backup could sign in.

## Moving the database from `dotnet run` into Docker

The development database is `src/JapanManager.Web/App_Data/japanmanager.db`.

1. Stop `dotnet run`, so all writes are in the main file.
2. Copy it to `backups/docker/import.db`.
3. Follow **Restore** with `import.db` instead of the backup name.
4. Delete `backups/docker/import.db`.

The account lives in the database, so it comes along with it. If the development database has no account, run `create-account` afterwards.

## Commands

`docker compose run --rm [-it] web <command>`. Locally, `dotnet run --project src/JapanManager.Web -- <command>`.

| Command | What it does |
|---|---|
| `migrate` | Backs up, then applies pending migrations |
| `create-account` | Creates the only account. Interactive |
| `reset-password` | Sets a new password and clears the lockout. Interactive |
| `seed` | Imports `seed/seed.local.json` into empty tables. Development only |
