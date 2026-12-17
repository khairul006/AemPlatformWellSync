# AemPlatformWellSync

**AemPlatformWellSync** is a .NET 10 worker service that copies Platform and Well data from the AEM API into Microsoft SQL Server.
It logs in to the API, downloads every platform with its wells, then inserts or updates the matching rows in the `Platform` and `Well` tables.

The service runs **one synchronization per start** and then exits. The exit code tells you whether it worked: `0` for success, `1` for failure.

## Features

Sync Worker (`SyncWorker`)
- Apply pending database migrations. The database and tables are created on the first run.
- Run one synchronization, then stop the application.
- If anything fails, log the error and exit with code `1`.

Synchronization (`SyncService`)
- Log in with `POST {ApiSettings.LoginPath}` and receive a bearer token.
- Download platforms and their wells with `GET {ApiSettings.PlatformWellPath}`.
- Upsert into `Platform` and `Well`, matched on the `Id` from the API.
  - A missing or `null` property keeps the stored value instead of erasing it.
  - A well without a `platformId` uses the platform it is nested under.
  - Rows that are no longer in the API response are **not** deleted.
- Skip invalid records and log a warning for each one:
  - A platform or well with a missing ID, or an ID that is not above 0.
  - A well whose platform is in neither the API response nor the database.
- Save everything in a single transaction, so a failed run leaves the data unchanged.
- Log how many rows were inserted, updated, unchanged and skipped for each table.

Error handling
- HTTP errors, network errors, timeouts and unreadable JSON from the API are logged as one clear message.
- There is no retry inside the service. Start it again to retry.

Hosting
- Runs as a console app, a Docker container or a Windows service.
- Logs to the console and to a daily rolling file, configured in the `Serilog` section.
- Optional Azure Key Vault for secrets.

---

## Infrastructure

This service depends on the AEM API and Microsoft SQL Server.

AEM API
- Set `ApiSettings.BaseUrl`, `ApiSettings.Username` and `ApiSettings.Password` in appsettings.
- `ApiSettings.PlatformWellPath` selects the endpoint to read:
  - `/api/PlatformWell/GetPlatformWellActual`
  - `/api/PlatformWell/GetPlatformWellDummy`

Microsoft SQL Server
- Set `ConnectionStrings.Default` in appsettings.
- There is no SQL script to run. The service creates the database, the tables and `__EFMigrationsHistory` by itself.
- The login needs permission to create the database (first run only), create and alter tables, and read and write data.
- The example connection string uses LocalDB, which is for development on Windows only. Use a full SQL Server instance for Docker and Windows service deployments.

---

## Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- Microsoft SQL Server, or [SQL Server Express LocalDB](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/sql-server-express-localdb) for development
- An AEM API account

---

## Getting Started

Run these commands from the repository root.

1. Create your config file. `appsettings.json` is git-ignored because it holds credentials.

   ```powershell
   Copy-Item AemPlatformWellSync/appsettings.json.example AemPlatformWellSync/appsettings.json
   ```

2. Fill in `ApiSettings.Username` and `ApiSettings.Password`, and check `ConnectionStrings.Default`.

3. Run the service:

   ```powershell
   dotnet run --project AemPlatformWellSync
   ```

A successful run ends like this:

```text
[INF] Platform: 0 inserted, 0 updated, 10 unchanged, 0 skipped.
[INF] Well: 0 inserted, 0 updated, 15 unchanged, 0 skipped.
[INF] Synchronization completed in 887 ms.
```

### Configuration

| Key | Description |
|---|---|
| `ConnectionStrings.Default` | SQL Server connection string |
| `ApiSettings.BaseUrl` | AEM API address |
| `ApiSettings.LoginPath` | Login endpoint |
| `ApiSettings.PlatformWellPath` | Platform and well endpoint |
| `ApiSettings.TimeoutSeconds` | Timeout for each API call, default `30` |
| `ApiSettings.Username`, `ApiSettings.Password` | AEM API credentials |
| `KeyVault.Uri` | Optional, Azure only. Loads secrets from this Key Vault |
| `KeyVault.ClientId` | Optional. Client ID of a user-assigned managed identity |
| `Serilog` | Log level, console and file output |

Settings are loaded in this order, and later sources override earlier ones:
1. `/app/config/appsettings.json` if it exists, otherwise `appsettings.json` next to the application.
2. Environment variables, with `__` between levels, e.g. `ApiSettings__Password`.
3. Azure Key Vault, with `--` between levels, e.g. `ApiSettings--Password`.

The `Serilog` section is read from the JSON file only. .NET User Secrets are not loaded.

### Exit Codes

| Code | Meaning |
|---|---|
| `0` | The synchronization completed |
| `1` | The config file is missing, startup failed, the synchronization failed, or the service was stopped before it finished |

### Changing the Database Schema

Change the entities or `AppDbContext`, then add a migration. It is applied the next time the service runs.

```powershell
# Once per machine. Use the same major version as the EF Core packages
dotnet tool install -g dotnet-ef --version 10.0.14

dotnet ef migrations add <MigrationName> --project AemPlatformWellSync
```

`appsettings.json` must exist, because the tool starts the application to read its configuration. The tool then stops it, so a `HostAbortedException` in the output is expected.

### Project Structure

```text
AemPlatformWellSync.slnx        solution
AemPlatformWellSync/            the worker service
├── Program.cs                  config, logging, dependency injection, exit code
├── Configs/                    settings classes (ApiSettings)
├── Interfaces/                 one interface per service and provider
├── Migrations/                 EF Core migrations
├── Models/
│   ├── DTOs/                   API request and response bodies
│   └── Entities/               database tables (Platform, Well)
├── Providers/                  database access (AppDbContext, DatabaseService)
├── Services/                   login, API download and synchronization
├── Utils/                      static helpers
├── Workers/                    SyncWorker
├── Properties/                 launch settings, WinX64 publish profile
├── appsettings.json.example    copy to appsettings.json
└── Dockerfile, .dockerignore
AemPlatformWellSync.Tests/      xUnit tests, see its README.md
docker-compose.yaml             builds and runs the image
README.md, RELEASE.md
```

---

## Architecture Overview

### Sequence Diagram

```mermaid
sequenceDiagram
    participant SW as Sync Worker
    participant DB as SQL Server
    participant SS as Sync Service
    participant API as AEM API

    %% =========================
    %% DATABASE MIGRATION
    %% =========================
    SW->>DB: Create database if needed, apply pending migrations

    %% =========================
    %% DOWNLOAD
    %% =========================
    SW->>SS: RunAsync
    SS->>API: POST LoginPath (username, password)
    API-->>SS: Bearer token
    SS->>API: GET PlatformWellPath
    API-->>SS: Platforms with nested wells

    %% =========================
    %% UPSERT
    %% =========================
    SS->>DB: Load existing platforms and wells by ID
    DB-->>SS: Existing rows
    SS->>SS: Insert, update or skip each record
    SS->>DB: Save all changes (one transaction)

    %% =========================
    %% RESULT
    %% =========================
    alt Success
        SS-->>SW: Counts per table
        SW->>SW: Stop, exit code 0
    else Any step failed
        SW->>SW: Log error, stop, exit code 1
    end
```

### Database Structure

```mermaid
erDiagram
    Platform ||--o{ Well : "has"

    Platform {
        int Id PK "from the API"
        nvarchar(256) UniqueName
        float Latitude
        float Longitude
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }

    Well {
        int Id PK "from the API"
        int PlatformId FK
        nvarchar(256) UniqueName
        float Latitude
        float Longitude
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
```

`CreatedAt` and `UpdatedAt` hold the values sent by the API, not the time of the synchronization. A platform that still has wells cannot be deleted.

---

## Versioning

This project uses the version specified in `AemPlatformWellSync/AemPlatformWellSync.csproj` under the `<Version>` element. Release notes are in [RELEASE.md](./RELEASE.md).

Make sure to update this version whenever changes are made that require a new Docker image or release.

---

## Dockerize

To build and push the Docker image:

```powershell
# Set the version manually. Ensure it matches the Version in AemPlatformWellSync.csproj
$env:APP_VERSION="1.0.0"

# Build and push the Docker image
docker compose build --push
```

Set your registry in the `image` line of `docker-compose.yaml` before pushing.

The image does not contain `appsettings.json`, because it holds credentials. Mount it at runtime:
- Docker Compose: put it in `./data/appsettings.json`. `docker-compose.yaml` mounts it read-only at `/app/appsettings.json`.
- Azure: mount it at `/app/config/appsettings.json`.

> ⚠️ `docker-compose.yaml` sets `restart: always`. The service exits after each synchronization, so Docker keeps starting it again and the synchronization repeats non-stop. To run it once and retry only after a failure, change it to `restart: on-failure`.

---

## Windows Deployment

### Publish
This packages the service into a single self-contained `.exe`, so the server does not need the .NET runtime installed. Use either option below.

Option 1: Publish profile (recommended)
- The publish settings are kept in `AemPlatformWellSync/Properties/PublishProfiles/WinX64.pubxml`.
- Visual Studio: right-click the project → **Publish** → select the `WinX64` profile → **Publish**.
- Terminal, from the repository root:

```powershell
dotnet publish AemPlatformWellSync/AemPlatformWellSync.csproj -p:PublishProfile=WinX64
```

Option 2: Command in terminal
- Same settings passed directly, without the profile. Run from the repository root:

```powershell
dotnet publish AemPlatformWellSync/AemPlatformWellSync.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:DebugType=none `
    -o publish/AemPlatformWellSync
```

Both options generate the following output:

```text
publish/AemPlatformWellSync
  |__ AemPlatformWellSync.exe
  |__ appsettings.json.example
  |__ aspnetcorev2_inprocess.dll
  |__ Microsoft.Data.SqlClient.SNI.dll
```

`appsettings.json` is **not** published. Each server keeps its own copy, so a redeploy never overwrites the server's credentials.

### Deploy
Copy the published files to the target location on the server:
```text
F:\Services\AemPlatformWellSync\
```

First deployment only: copy `appsettings.json.example` to `appsettings.json` in the same folder and fill in the values.
- Set the Serilog file `path` to an absolute path, e.g. `F:/Services/AemPlatformWellSync/Logs/worker-.log`. A Windows service starts in `C:\Windows\System32`, so a relative path would write there.
- Point `ConnectionStrings.Default` to a full SQL Server instance, and make sure the account that runs the service can log in to it.

### Run on a Schedule
The service synchronizes once and exits, so it needs something to start it. For a regular synchronization, create a task in Windows Task Scheduler that runs `AemPlatformWellSync.exe`. The task's last run result shows the exit code.

### Register as a Windows Service
Use this if one synchronization each time the server starts is enough. Open **PowerShell as Administrator**, then run:
```powershell
sc.exe create AemPlatformWellSync binPath= "F:\Services\AemPlatformWellSync\AemPlatformWellSync.exe" start= auto

# Start again 60 seconds after a failed synchronization (failure counter resets after 1 day)
sc.exe failure AemPlatformWellSync reset= 86400 actions= restart/60000/restart/60000/restart/60000
```

Start the service:

```powershell
Start-Service AemPlatformWellSync
```

Check the result:

```powershell
Get-Service AemPlatformWellSync
```

`Stopped` is the normal status after a synchronization. Check the log file to confirm that it completed.

### Upgrade
Make sure the service is not running, then replace `AemPlatformWellSync.exe` and keep the server's `appsettings.json`. New database migrations are applied on the next run.

## Contributor
- Jack of all trades - [Naisu](mailto:khairulzamidi2000@gmail.com)
