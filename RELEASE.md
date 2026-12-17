# Release Notes

## Version 1.0.0 - [Release Date: 2026-12-17]

The first release. It is a .NET 10 worker that copies Platform and Well data from the AEM API into Microsoft SQL Server.

### ✨ Features

- **Platform and well sync**: Logs in to the AEM API, downloads all platforms with their wells, and saves them to the `Platform` and `Well` tables. It runs once per start, then exits.
- **Insert or update**: Rows are matched on the `Id` from the API, so running the sync again does not create duplicates. A missing or `null` property keeps the stored value. Rows that are no longer in the API response are not deleted.
- **All or nothing**: Platforms and wells are saved in a single transaction. If a run fails, the data stays as it was.
- **Invalid records**: A record without a valid ID, or a well whose platform does not exist, is skipped with a warning. The rest are still saved.
- **Automatic database setup**: The service creates the database and tables on the first run, and applies new EF Core migrations on later runs. There is no SQL script to run.
- **Run summary**: Logs how many rows were inserted, updated, unchanged and skipped for each table, and how long the run took.
- **Exit codes**: Returns `0` when the sync completes and `1` when it does not, so Docker, Windows and schedulers can detect a failed run.
- **API errors**: HTTP errors, network errors, timeouts and unreadable responses are logged as one clear message.
- **Azure Key Vault**: Secrets load from Key Vault when `KeyVault.Uri` is set. A secret named `ApiSettings--Password` overrides `ApiSettings.Password`.
- **Hosting**: Runs as a console app, a Docker container or a Windows service. The `WinX64` publish profile builds a single self-contained `.exe`.

### 🔧 Changes

- **Worker template code removed**: The project started from a worker template. Its example workers and its RabbitMQ, PostgreSQL, Redis, Elasticsearch and Oracle code are removed. SQL Server access now uses EF Core.

### ⚙️ Config (`appsettings.json`)

- Add `ConnectionStrings.Default` with the SQL Server connection string.
- Add `ApiSettings.BaseUrl`, `ApiSettings.LoginPath` and `ApiSettings.PlatformWellPath`.
- Add `ApiSettings.Username` and `ApiSettings.Password`.
- Add `ApiSettings.TimeoutSeconds` (optional, default `30`).
- Add `KeyVault.Uri` and `KeyVault.ClientId` (optional, Azure only).
