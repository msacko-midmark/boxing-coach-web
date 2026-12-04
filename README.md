# Cornerwork Boxing Coach

Cornerwork is a boxing-focused training planner and workout tracker built with .NET 10, Blazor Server, ASP.NET Core Identity, and SQLite. The application helps athletes create a profile, receive personalized plan recommendations, log completed sessions, and review long-term training history.

## Documentation

- [User Manual](docs/user-manual.md)
- [Technical Specification](docs/technical-specification.md)

## Product Summary

Cornerwork blends three activities into one coaching workflow:

- Profile-based recommendation: each athlete sets goal, experience, preferred minutes, and training days.
- Plan discovery: the app ranks workout plans by focus match, difficulty fit, and duration fit.
- Workout creation: signed-in users can create shared workouts with ordered exercises. All signed-in users can see and log them; do not include private information. Community workouts are not reviewed or included in coach recommendations; moderation and abuse controls are needed before broad public use.
- Boxer-inspired styles: filter original workouts inspired by Ali, Tyson, Mayweather, Hearns, Crawford, and Lomachenko. These are not their actual training routines or endorsements.
- Workout logging: athletes record session intensity, perceived effort, and personal notes for trend analysis.
- Guided player: run drills and adjustable rest intervals, pause or skip, and optionally enable sound and vibration. Timers use deadlines rather than tick counts; browser background alerts may be delayed. Progress is kept in the current tab's session storage for reload/reconnect, not across tabs or after closing the tab. A workout with at least one timed round automatically saves when connected; leave the page open or reopen it in the same tab to retry after an interruption. History records the server save time and rounded timer duration, excluding pauses; timed rounds are not proof that a drill was physically performed.
- Weekly plan: a UTC Monday-to-Sunday schedule uses the training-days preference and suggests technique, conditioning, and recovery. Move or skip sessions; changes are saved to the account, and preference changes apply when a future week is generated.

The app is designed for a single-user or small-team environment and emphasizes simplicity, privacy, and repeatable coaching decisions.

## Quick Start

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Run locally

```powershell
dotnet tool restore
dotnet restore
dotnet run --project .\BoxingCoach.Web\BoxingCoach.Web.csproj
```

Then browse to the HTTPS URL printed by the terminal, create an account, and visit the athlete profile page to begin customizing your training.

The default SQLite database is `boxing-coach.db` relative to the app process's working directory. Existing local databases remain in place. Set `SQLITE_DB_PATH` to an absolute writable path to override the database file, or configure `ConnectionStrings__DefaultConnection` directly; the app creates the parent directory when needed. Both EF Core and the backup service use the same effective connection.

## Features

- Identity-based account creation and sign-in
- Personalized recommendation engine for technique, conditioning, defense, power, and recovery plans
- Seeded boxing training catalog with structured exercises and cues
- History dashboard with prior workout sessions and totals
- Goal, duration, and training schedule preferences per user
- Admin-only database backup and restore tools
- Responsive UI with Blazor Server interactive components
- Health endpoint at `/healthz`

## Email limitations

The app does not send email or require account confirmation to sign in. Email confirmation, email changes, and password recovery by email are unavailable until a real email provider is configured. This configuration is not suitable for public production use.

## Administrator configuration

1. Register the account and enable an authenticator under Account > Two-factor authentication. A trusted operator must verify and confirm the email separately; the app currently cannot send a confirmation link.
2. Obtain the account's Identity user ID through a trusted operator or a secured database query.
3. Configure `Admin__UserIds__0` with that exact ID using deployment configuration or secrets, then restart the app.
4. If the browser was previously remembered, select **Forget this browser** under Account > Two-factor authentication. Sign out and sign in using a password and authenticator code. Do **not** choose “Remember this machine”; administrator operations require a fresh MFA-authenticated session. Passkey-only sign-in does not currently satisfy this policy.

Only confirmed accounts explicitly listed in `Admin:UserIds` can receive the role. Startup removes old and unlisted administrator grants; removing an ID also prevents subsequent backup operations. No administrator is configured by default. Configuration is authoritative, so do not edit the database role manually.

Account POST requests are rate limited by the connecting IP, and repeated failed password attempts use Identity lockout. When deploying behind a proxy, configure trusted forwarded headers and networks for the hosting environment; otherwise clients may share the proxy's limit.

## Database Notes

- Backups are saved under `App_Data/Backups` by default.
- The `DatabaseBackups__Directory` setting can redirect backups to durable storage.
- Restores create a `pre-restore` snapshot before replacing current data.
- The backup lock is process-local and is not a distributed lock for multi-instance coordination.
- Account deletion removes profile, session, and weekly-plan data from the active database. Existing backups may retain deleted data; operators must define retention, secure backups, and handle deletion if restoring an older snapshot.

## Railway deployment with SQLite

The root `Dockerfile` publishes the .NET 10 app. Before starting it on Railway:

1. Attach a [Railway Volume](https://docs.railway.com/volumes) to the application service at exactly `/data`. Use one replica. Railway volumes can cause brief downtime during redeployment.
2. Set `SQLITE_DB_PATH` to `/data/app.db`, `DatabaseBackups__Directory` to `/data/backups`, and `PORT` to `8080`. The app listens on `0.0.0.0:$PORT` and refuses to start on Railway if the expected volume settings or database path are missing. The volume mount environment variable is a configuration check, not independent proof that the mount is healthy; verify the volume in Railway.
3. In the service's **Settings > Source**, set **Root Directory** to `/` (the repository root), not `BoxingCoach.Web`. Railway detects the root `Dockerfile`; `RAILWAY_DOCKERFILE_PATH=Dockerfile` can explicitly select it. Clear custom build/start commands so the image entrypoint is used. A subdirectory root hides the root Dockerfile. Configure public networking to target port `8080` and health checks to `/healthz`. Review these settings before manually deploying; changing Railway settings may stage or trigger a deployment.
4. The app persists ASP.NET Core Data Protection keys at `/data/keys` on the same Volume, with a stable application name. These keys protect sign-in cookies and antiforgery tokens and must survive releases along with the database. Newly created key directories on Linux are owner-only. Restrict Volume and backup access: the key XML files are not encrypted by an application-level certificate by default. Never commit or expose this directory through static files. Database migrations run at application startup, after the volume is mounted. Test a backup before schema-changing deployments.

**Existing data:** A newly attached volume is empty; it does not automatically contain your local database. To transfer data, create and validate a consistent SQLite backup using the existing backup service or SQLite's online backup API. With the app stopped, upload the backup as `app.db` at the root of the intended volume before starting the service. For example, after selecting the correct Railway project and environment, use `railway volume files --volume <volume-name> upload .\validated-backup.db /app.db`. Do not use `--overwrite` or replace an existing database without first backing it up and confirming the target. If the volume cannot be accessed while the app is stopped, arrange a maintenance workflow before transferring it; never upload over an active SQLite database. SQLite WAL databases must not be copied as a lone live `.db` file. Treat backups as sensitive, and verify your restore and retention policy.

To verify persistence, create a recognizable workout entry, refresh and confirm it is present, then redeploy without removing or replacing the volume. Once healthy, confirm the same entry remains and the service still has the same `/data` volume attached. Schedule Railway Volume backups and test recovery separately; this test has not been performed until the actual Railway deployment exists.

Production readiness also requires a trusted reverse-proxy/forwarded-headers configuration; otherwise redirects and client-IP rate limits may not behave as intended. Email confirmation and password reset remain unavailable.

### Form submissions return HTTP 400

The training forms require the Blazor JavaScript runtime. In browser developer tools, verify `/_framework/blazor.web.js` returns **200** with a JavaScript content type, not a 404 HTML page. If it is missing, pages may render but their interactive handlers do not run, and submitting an unnamed interactive form becomes an invalid HTTP POST. Do not work around this by disabling antiforgery or merely adding form names. Use the repository-root Docker build above; it publishes the app and asserts that the Blazor boot script and static asset manifest are included. Verify the script loads and an interactive form saves after deployment.

The app project explicitly sets `RequiresAspNetWebAssets=true`. In .NET 10, restoring before `.razor` files have been copied can otherwise omit the implicit Blazor framework-assets dependency. This affects project-only restore layers in Docker and automatic builders that restore before copying sources: compilation succeeds, but `blazor.web.js` is missing. Keep this property and the Dockerfile asset checks; do not remove a failing asset check to make an incomplete image deploy. CI builds the production Docker image separately from the .NET tests to cover this restore order.

An antiforgery error such as **"The key ... was not found in the key ring"** means the browser has a token from a previous key ring. The `/data/keys` persistence configuration prevents key loss on future releases but cannot recover keys already lost. After the first corrected deployment, close old tabs, clear site cookies for the app, sign in again, and reload the form. This signs you out but does not delete database records. Do not delete the database or the Volume to fix a cookie/token problem.

For non-Railway hosting or an isolated local production-mode test, `DataProtection__KeysDirectory` can specify a private persistent directory. Railway always uses `/data/keys`, regardless of this optional local setting. Keep the existing keys when restarting or redeploying, and protect key backups with the same care as the database.

## Validation

```powershell
dotnet build .\BoxingCoach.Web.slnx --configuration Release
dotnet test .\BoxingCoach.Web.slnx --configuration Release --no-build
node --test .\BoxingCoach.Web.Tests\workout-player.test.mjs
```

## Script helpers

The repository includes a few PowerShell helpers in [scripts](scripts) for common local workflows.

### Release build and guarded Railway deployment (Bash)

This repository is Blazor Server, not React: there is no `package.json`, npm install, or separate frontend build. The .NET build compiles the Razor UI and includes static assets. SQLite is the required database; these scripts do not provision PostgreSQL or run Flyway.

Run these scripts with Bash (Git Bash on Windows, WSL with its own .NET SDK, Linux, or macOS), not directly in PowerShell. Paths inside the scripts use Bash syntax and are resolved from the script location, so the caller's working directory does not affect the build.

```bash
bash scripts/build.sh
```

The [build script](scripts/build.sh) stops on any failed command or pipeline. It performs, in order:

1. `dotnet tool restore --tool-manifest dotnet-tools.json`: installs/restores the repository-pinned EF Core tool.
2. `dotnet restore BoxingCoach.Web.slnx`: restores the app and test project's NuGet dependencies.
3. `dotnet build BoxingCoach.Web.slnx --configuration Release --no-restore`: compiles both projects, including the Blazor frontend.
4. `dotnet test BoxingCoach.Web.Tests/BoxingCoach.Web.Tests.csproj --configuration Release --no-build --no-restore`: runs the real existing MSTest suite, including component, recommendation, backup, and SQLite storage tests.
5. `dotnet publish BoxingCoach.Web/BoxingCoach.Web.csproj --configuration Release --no-build --no-restore`: creates the production app in `BoxingCoach.Web/bin/Release/net10.0/publish`.

The script requires the .NET 10 SDK. It does not delete files, stop running apps, alter the production database, or deploy.

Before using the [deploy script](scripts/deploy.sh), install the [Railway CLI](https://docs.railway.com/guides/cli) and [jq](https://jqlang.org/download/). Use a current Railway CLI that supports the JSON `service list` output (`isLinked`, `volumes`, `regions`, and `replicas`). Authenticate and link the repository yourself:

```bash
railway login
railway link --project <project-id> --service <service-id> --environment <environment-id>
```

`login` authenticates locally; never put tokens in these scripts. `link` selects an **existing** project, service, and environment for this directory; replace each placeholder with its exact UUID from the intended Railway dashboard. The deploy script never links or creates resources for you.

Complete the SQLite Volume setup above first. Keep exactly one configured replica across all regions, mount the persistent Volume at `/data`, and set `SQLITE_DB_PATH=/data/app.db`, `DatabaseBackups__Directory=/data/backups`, and `PORT=8080` in Railway. Do not manually fake Railway's generated `RAILWAY_VOLUME_MOUNT_PATH`. For a service with no deployment history, the CLI may not report replica configuration; the script deliberately refuses when it cannot verify one replica. Review the initial deployment separately rather than bypassing the guard.

Select the repository root as the Railway source root, use the existing root [multi-stage Dockerfile](Dockerfile), and leave build/start command overrides unset. It restores and publishes the actual .NET project in an SDK stage and runs `dotnet BoxingCoach.Web.dll` in an ASP.NET runtime stage. No Node stage is needed. This explicit container build avoids reliance on automatic builder detection; it runs as root to permit writes to the mounted Volume, so review Volume ownership before adopting a non-root runtime. Migrations belong at startup, not in the Docker build, where the Volume is unavailable. The [Docker ignore rules](.dockerignore) exclude local databases, secrets files, and build outputs from the container context.

For manual-only releases, disconnect GitHub autodeploys in Railway and do not add a push-triggered deploy workflow. The existing GitHub workflow only builds and tests. Verify a current recoverable database backup before schema-changing releases.

Only when ready to deploy, run this yourself:

```bash
bash scripts/deploy.sh <project-id> <service-id> <environment-id>
```

The script validates UUID arguments, runs the complete local build first, checks that `railway` and `jq` exist, and displays `railway --version`. It then uses read-only commands:

- `railway status --json` verifies the locally linked project ID.
- `railway service list --json` verifies the linked service, its `/data` Volume, and exactly one configured replica.
- `railway variable list --json` verifies the linked project/service/environment IDs and required storage/port settings. Its output can contain secrets: it is piped directly to a check, never printed or saved. Do not run this script with Bash tracing (`-x`).

Any failed, missing, or unrecognized check aborts. The script displays the target UUIDs and current source directory (including uncommitted files). It requires a terminal and the exact confirmation phrase `deploy <project-id>/<service-id>/<environment-id>`; EOF, a pipe, an empty reply, or any mismatch cancels. Only then does it execute:

```bash
railway up --ci --project <project-id> --service <service-id> --environment <environment-id>
```

This uploads the repository and streams the Railway build with explicit target IDs. It does not bypass Git ignore rules. A zero exit code alone is not proof of a healthy release: verify **SUCCESS for that submitted deployment**, check `/healthz`, and perform the persistence test above. A skipped upload is not a deployment. Never commit tokens, secret values, `.env` files, or `.db`/`.sqlite` files; Git ignore rules do not protect files that were already tracked.

### Clean build

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

This removes only the project’s known `bin` and `obj` folders, restores dependencies, and rebuilds the solution. It exits with an error if any step fails.

### Start the app

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1
```

This checks whether the project is already running, stops only that project process when present, starts it again, and confirms the app responds on the expected local URL.

### Run tests and export a PDF report

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\test.ps1
```

This runs the solution tests, saves the raw output and TRX results under `.test-results`, writes an HTML summary, and exports a PDF version of the report. The generated PDF is saved in the `.test-results` folder, with names like `test-report-YYYYMMDD-HHMMSS.pdf`.

> Requires a Chromium-based browser such as Microsoft Edge or Google Chrome to be installed on the machine.

### Assumptions and safety notes

- Cleanup is limited to the known project outputs in the app and test folders only; it does not delete the repository root, user profile, or a drive.
- The app restart logic identifies the project by its exact project file path in the `dotnet` command line and by the `BoxingCoach.Web.dll` host, so unrelated processes are not targeted.
- The app is started through its normal local development command: `dotnet run --project ... --launch-profile https`.
- Test reports are written to `.test-results` and the PDF export depends on a Chromium-based browser being installed.

### Latest generated report

The current generated PDF report is in [.test-results](.test-results), with the latest run saved as [.test-results/test-report-20261023-112544.pdf](.test-results/test-report-20261023-112544.pdf).

### Brief reflection

1. What did the AI-generated draft get right?
   - It correctly identified the project as a .NET 10 solution, proposed a safe minimal cleanup scope, and matched the app’s local run flow to `dotnet run` with a launch profile.

2. What did you need to correct or verify?
   - I corrected the script behavior to target only exact project outputs and project processes, verified the browser discovery logic for Windows installs under `Program Files (x86)`, and checked that exit codes and file creation were handled explicitly.

3. What safety or reliability issue did you consider most carefully?
   - The most important issue was avoiding broad or unintended deletion and process termination. I constrained cleanup to known output folders and limited process matching to the specific project path so the scripts would not kill unrelated programs.

## Coaching Disclaimer

Cornerwork provides general fitness and boxing recommendations, not medical advice. Train within your ability, use appropriate protective equipment, and consult a qualified coach for contact work or technical corrections.

## Repository Layout

```text
BoxingCoach.Web.slnx
BoxingCoach.Web/
  Components/          Blazor pages, layouts, and identity UI
  Data/                EF Core entities, migrations, and seed data
  Services/            Recommendations and backup operations
  wwwroot/             CSS and static assets
BoxingCoach.Web.Tests/
  MSTest validation suite
docs/
  user-manual.md
  technical-specification.md
```