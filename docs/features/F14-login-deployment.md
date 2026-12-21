# F14: Login and deployment

**Model:** Opus 5.5, then a review window | **Depends on:** F13 | **Requirements:** 5

## Goal

Run the app in Docker on my own PC, behind a login, with daily backups and a tested restore. No public hosting: it must be free and reachable only from this machine.

## Scope

- ASP.NET Core Identity with one account
- Docker Compose on Docker Desktop, with a persistent volume
- Automatic backups and a tested restore

**Out of scope:** public hosting, HTTPS certificates, reverse proxies, registration, roles, third-party sign-in and email.

## Decisions

- Hosting was dropped (Dec 2026): it had to be free, and the free container platforms have no persistent disk for SQLite. The app runs locally in Docker Desktop instead.
- The published port is bound to `127.0.0.1`, so other devices can't reach it. Browsers accept `Secure` cookies on `http://localhost`, so no TLS is needed.
- The database and Data Protection keys are in a Docker named volume (the WSL2 ext4 disk), not a Windows bind mount, which can break SQLite locking. Backups go to a bind mount (`backups/docker`), so they are plain files on the Windows disk, outside the container.
- Password: no minimum length, no composition rules (only non-empty). Lockout: 5 failures, then 15 minutes.
- The login cookie is always `Secure`. The antiforgery cookie is `Secure` only over HTTPS: antiforgery refuses `SecurePolicy = Always` on a plain-HTTP request.
- The container only accepts the host names `localhost` and `127.0.0.1` (`AllowedHosts`), which blocks DNS rebinding.
- The code lives in `Features/Auth`, because `Account` is already a Savings entity.

## Data model

Identity tables in the existing `AppDbContext`, from `Microsoft.AspNetCore.Identity.EntityFrameworkCore`. Existing tables don't change.

## Rules

**Login:**

- Every page and endpoint requires login by default, through a fallback policy. Only the login page, the health check, the error page and static assets are public.
- The F13 export endpoints and the Blazor connection must require login too.
- There is no registration page or endpoint. The account is created by a one-time command that refuses to run if an account exists and never takes the password as an argument, since that can end up in shell history.
- Lock the account temporarily after repeated failures, and require a long password.
- Cookies are `Secure`, `HttpOnly` and `SameSite=Lax`. Return URLs must be local.
- Login and logout set cookies, so those pages must render statically and not through the interactive circuit. The app uses global interactivity, so exclude them explicitly.
- Logout is a POST with antiforgery protection.
- Provide a command to reset the password, because there is no email recovery.

**Deployment:**

- One container, because SQLite and Blazor circuits aren't shared between instances.
- The database and the Data Protection keys are on the persistent volume. Without the keys, every rebuild logs the user out.
- The container runs as a non-root user that can write to the volume.
- Secrets come from environment variables.
- The health check confirms database access and reveals no details.
- Development-only features, such as the `seed` command, aren't available in production.
- Migrations run as an explicit `migrate` command, which backs up first.

**Backups:**

- Create them with `VACUUM INTO`. Copying the file of a running database can give a corrupt backup.
- Daily, keeping the last 14, written outside the container.

## Tests

- Anonymous requests to pages and export endpoints are redirected
- The health check works without login
- The registration route doesn't exist
- A second account can't be created
- An external return URL is ignored
- A backup opens and has the same row counts as the original

## Tasks

- [x] Add Identity and its migration
- [x] Add login, logout and the fallback policy with tests
- [x] Add the account and password commands
- [x] Add the health check, Data Protection storage, the migrate command, and limit seed to Development
- [x] Add the backup job and a written restore procedure in `docs/operations.md`
- [x] Set up Docker Compose for local use
- [x] Run in Docker with fictional data and check it
- [x] Run `/security-review` and fix its findings
- [x] Move the real database after the user approves

## Acceptance criteria

- [x] No data is reachable without logging in, checked from a private browser window
- [x] Data and login survive recreating the container
- [x] A backup has been restored successfully in a separate environment
- [x] The app is reachable only from this machine
