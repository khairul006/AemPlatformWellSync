# AemPlatformWellSync

**AemPlatformWellSync** is a `dotnet new` template for .NET 10 worker services that consume messages, call other systems and store the results.
It ships the Teras building blocks (RabbitMQ, PostgreSQL, Redis, Elasticsearch, Oracle, SQL Server, Serilog, Azure Key Vault, Docker, Windows service) and a small working example:
- **Client Worker** consumes a message, posts it to an API and publishes the result.
- **Persistor Worker** consumes that result and saves it to PostgreSQL.
- **Demo Sync Worker** runs a job on a timer, with no queue.

Each queue worker has its own queue, ACK/NACK handling and retry queues, so a failure in one does not block the other.

> ⚠️ **Note:** This is a **template**, not a complete, ready-to-deploy application. It builds successfully out of the box, but anyone using it should modify the services and models according to their own project needs and requirements.

---

## Features

Building blocks
- ✅ RabbitMQ: one shared connection, consumers with manual ACK, pooled publisher channels, TTL retry queues, AMQPS
- ✅ PostgreSQL connection handling (Npgsql + Dapper)
- ✅ Oracle and Microsoft SQL Server providers (`OracleService`, `SqlServerService`), not registered by default
- ✅ Redis connection handling (strings and hashes)
- ✅ Elasticsearch typed `HttpClient` (`IElasticSearchService`: index and update documents)
- ✅ Security utilities: HMAC SHA256 (`HashUtil`), JWS HS256 + JWE A256GCM (`SecurityUtil`), RS256 (`RsaSecurityUtil`)
- ✅ Optional Azure Key Vault secrets: set `KeyVault:Uri` (and `KeyVault:ClientId` for a user-assigned identity); secret `PostgreSQL--Password` overrides `PostgreSQL:Password`
- ✅ Serilog logging to console and a daily rolling file, configured in `appsettings.json`
- ✅ Non-zero exit code when startup or a worker fails, so Docker, Azure and Windows service recovery see it
- ✅ Runs as a console app, a Docker container or a Windows service

Client Worker (`ClientWorker` → `TxnService`)
- Consume `TxnMsg` messages from `Queues.Client` (`TXN.REQUEST`).
- Messages that cannot be deserialized are ACKed and dropped.
- POST the message as JSON to `{Application.ApiUrl}/transactions`.
  - If the API cannot be reached or returns a non-2xx status, the message is NACKed and RabbitMQ redelivers it.
- Publish the message and the API response (`TxnResponsePst`) to `Exchanges.Persistor`. Every attempt is published, so retried calls are saved too.
- If the response code is in `TxnService.RetryPolicies`, retry through a TTL queue:
  - `BUSY`: up to 3 retries, after 5s, 30s and 5m.
  - `TIMEOUT`: 1 retry, after 30s.
  - After the last retry the message is dropped and logged at Warning.
- Any other response code: ACK.

Persistor Worker (`PersistorWorker` → `PersistorService`)
- Consume `TxnResponsePst` messages from `Queues.Persistor` (`TXN.RESPONSE`).
- Messages that cannot be deserialized are ACKed and dropped.
- Upsert into the `txn` table, keyed on `transaction_id`, so a re-delivered message updates the row instead of duplicating it.
- On a database error, retry after 30s, 5m and 30m, then drop the message.

Demo Sync Worker (`DemoSyncWorker`)
- Run once at startup, then every `Application.DemoSync.SyncInterval` (default `00:01:00`).
- The job (`SyncAsync`) only logs. Replace it with your own, e.g. reloading a lookup table into memory.
- A failed run is logged and the next tick tries again.

Each queue worker is switched on or off with `RabbitMQ.Default.Queues.<Worker>.Enabled` (`Client`, `Persistor`), and the sync worker with `Application.DemoSync.SyncEnabled`.

---

## Use Case

This template is suitable for:

- Background processing services
- Message-driven architectures
- Queue-based data processing
- Integration services between systems
- Scheduled jobs (cache refresh, data sync)

---

## Example Project Flow

1. `ClientWorker` consumes a `TxnMsg` from `TXN.REQUEST`.
2. `TxnService` posts it to the external API and gets a `TxnResponse` back.
3. `TxnService` publishes the message and response to the `TXN` exchange, which routes it to `TXN.RESPONSE`.
4. Depending on the response code, the original message is ACKed or sent to a retry queue.
5. `PersistorWorker` consumes the result from `TXN.RESPONSE` and `PersistorService` upserts it into the `txn` table.

### Sequence Diagram

```mermaid
sequenceDiagram
    participant Q1 as RabbitMQ (TXN.REQUEST)
    participant CW as Client Worker
    participant API as External API
    participant EX as RabbitMQ (TXN exchange)
    participant Q2 as RabbitMQ (TXN.RESPONSE)
    participant PW as Persistor Worker
    participant DB as PostgreSQL (txn)
    participant DS as Demo Sync Worker

    %% =========================
    %% CLIENT WORKER FLOW
    %% =========================
    Q1->>CW: TxnMsg
    CW->>API: POST {ApiUrl}/transactions

    alt API unreachable or non-2xx
        CW-->>Q1: NACK (redelivered)
    else TxnResponse received
        API-->>CW: TxnResponse (responseCode)
        CW->>EX: Publish TxnResponsePst (routing key TXN.RESPONSE)
        EX->>Q2: Route to TXN.RESPONSE

        alt BUSY
            CW-->>Q1: Retry via .retry.5s → .retry.30s → .retry.5m, then drop
        else TIMEOUT
            CW-->>Q1: Retry once via .retry.30s, then drop
        else Other code
            CW-->>Q1: ACK
        end
    end

    %% =========================
    %% PERSISTOR WORKER FLOW
    %% =========================
    Q2->>PW: TxnResponsePst
    PW->>DB: Upsert txn (on transaction_id)

    alt Success
        PW-->>Q2: ACK
    else Database error
        PW-->>Q2: Retry via .retry.30s → .retry.5m → .retry.30m, then drop
    end

    %% =========================
    %% DEMO SYNC WORKER FLOW
    %% =========================
    loop At startup, then every SyncInterval
        DS->>DS: SyncAsync (replace with your job)
    end
```

### RabbitMQ Structure

```mermaid
flowchart LR
    subgraph RMQ["RabbitMQ (RabbitMQ.Default)"]
        Q_REQ[("TXN.REQUEST<br/>Queues.Client")]
        Q_REQ_R[("TXN.REQUEST.retry<br/>.5s / .30s / .5m")]
        EX{{"TXN (direct)<br/>Exchanges.Persistor"}}
        Q_RSP[("TXN.RESPONSE<br/>Queues.Persistor")]
        Q_RSP_R[("TXN.RESPONSE.retry<br/>.30s / .5m / .30m")]
    end

    CW(["ClientWorker<br/>TxnService"])
    PW(["PersistorWorker<br/>PersistorService"])
    API["External API<br/>Application.ApiUrl"]
    DB[("PostgreSQL<br/>txn")]

    Q_REQ -->|consume| CW
    CW -->|POST /transactions| API
    CW -->|publish, routing key TXN.RESPONSE| EX
    EX -->|binding TXN.RESPONSE| Q_RSP
    Q_RSP -->|consume| PW
    PW -->|upsert| DB

    CW -.->|retry| Q_REQ_R
    Q_REQ_R -.->|TTL expires| Q_REQ
    PW -.->|retry| Q_RSP_R
    Q_RSP_R -.->|TTL expires| Q_RSP

    class Q_REQ,Q_REQ_R,Q_RSP,Q_RSP_R queue
    class EX exchange
    class CW,PW svc
    class API,DB ext

    classDef queue fill:#e3f2fd,stroke:#1565c0
    classDef exchange fill:#fff3e0,stroke:#ef6c00
    classDef svc fill:#e8f5e9,stroke:#2e7d32
    classDef ext fill:#fce4ec,stroke:#ad1457
```

A retry queue has a message TTL and dead-letters back to its main queue through the default exchange. The `retry-count` header tells the service which attempt it is on.

---

## Requirements

- [.NET 10.0 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- RabbitMQ (`Client` and `Persistor` queue workers)
- PostgreSQL (`Persistor` worker, `txn` table)
- Optional, only if you use their providers: Redis, Elasticsearch, Oracle, Microsoft SQL Server

---

## Infrastructure

The example workers need the following to exist before they start. The service does not create queues, exchanges or tables.

Postgres
- Create the `txn` table with [`AemPlatformWellSync/Seed/txn.sql`](./AemPlatformWellSync/Seed/txn.sql).

RabbitMQ
- Create the queues defined in appsettings `Queues.Client` (`TXN.REQUEST`) and `Queues.Persistor` (`TXN.RESPONSE`).
- Create the exchange defined in appsettings `Exchanges.Persistor` (`TXN`) as a **direct** exchange, and bind `TXN.RESPONSE` to it with routing key `TXN.RESPONSE`.
- Retry queues are created automatically when each worker starts:
  - Client: `TXN.REQUEST.retry.5s`, `.retry.30s`, `.retry.5m` (from `TxnService.RetryPolicies`).
  - Persistor: `TXN.RESPONSE.retry.30s`, `.retry.5m`, `.retry.30m` (from `PersistorService.RetryPolicies`).

Redis, Elasticsearch
- Set `Redis.*` and `ElasticSearch.*` in appsettings only when your code uses them.

---

## Getting Started

1. Clone the repository

   ```bash
   git clone https://github.com/khairul006/AemPlatformWellSync.git
   ```

2. Copy `AemPlatformWellSync/appsettings.json.example` to `AemPlatformWellSync/appsettings.json` and fill in the RabbitMQ, PostgreSQL and `Application.ApiUrl` values. `appsettings.json` is git-ignored.

3. Create the [infrastructure](#infrastructure), then switch on the workers you want: `RabbitMQ.Default.Queues.Client.Enabled`, `RabbitMQ.Default.Queues.Persistor.Enabled` (both `false` in the example) and `Application.DemoSync.SyncEnabled`.

4. Run the worker service from the repository root:

   ```bash
   dotnet run --project AemPlatformWellSync
   ```

### Project Structure

```text
AemPlatformWellSync.sln              solution, one folder per project
AemPlatformWellSync/                 the worker service
├── Program.cs                  config path, Serilog, Key Vault, DI, workers on/off
├── Configs/                    one settings class per appsettings section
├── Interfaces/                 one interface per service and provider
├── Providers/                  infrastructure clients (RabbitMQ, Postgres, Redis, Elasticsearch, Oracle, SQL Server)
├── Services/                   business logic (TxnService, PersistorService)
├── Workers/                    background workers (ClientWorker, PersistorWorker, DemoSyncWorker)
├── Models/                     messages, API bodies, RabbitmqHandlerResult / RetryPolicy
├── Converters/                 System.Text.Json converters
├── Utils/                      static helpers (hash, JWS/JWE, RSA, money, dates)
├── Seed/                       SQL for the tables the service uses
├── Properties/                 launch settings, WinX64 publish profile
├── appsettings.json.example    documented config; copy to appsettings.json
└── Dockerfile, .dockerignore
AemPlatformWellSync.Tests/           xUnit tests, mirrors AemPlatformWellSync/ (not added yet)
docker-compose.yaml             builds and runs the image
.template.config/               dotnet new template definition, covers the whole solution
README.md, RELEASE.md
```

---

## Register .NET Worker Template

After cloning or pulling this repository, register the template with your local .NET CLI.

1. Go to the repository root (the folder holding `.template.config`)

   ```powershell
   cd AemPlatformWellSync
   ```

2. Register the template

   ```powershell
   dotnet new install . --force
   ```

   > Use `--force` to replace an existing installation with the latest version.

3. Verify the template

   ```powershell
   dotnet new list
   ```

   You should see:

   ```text
   Template Name          Short Name       Language  Tags
   ---------------------  ---------------  --------  ---------------
   TERAS Worker Template  AemPlatformWellSync   [C#]      Worker/Template
   ```

4. Create a new Worker Service (recommended: from the terminal)

   ```powershell
   dotnet new AemPlatformWellSync -n MyWorker -o C:\Development\DotNet\MyWorker
   ```

   Without `-o`, it creates a `MyWorker/` folder in the current directory.

The template is now registered and ready to use. The new solution gets `MyWorker.sln`, a `MyWorker/` project and the same files as this repository, with `AemPlatformWellSync` renamed to `MyWorker`:

```text
MyWorker/
├── MyWorker.sln
└── MyWorker/MyWorker.csproj
```

> **Visual Studio:** in **Create a new project**, tick **Place solution and project in the same directory**. When it is unticked, Visual Studio adds its own solution folder and puts this template (which already contains a solution) inside a project folder, giving three folder levels: `MySolution\MyWorker\MyWorker\MyWorker.csproj`. This is Visual Studio behaviour ([dotnet/templating #5022](https://github.com/dotnet/templating/issues/5022)); the template is marked as a solution template so Visual Studio at least drops its own extra `.sln`.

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

The image does not contain `appsettings.json` (it holds passwords and keys). Mount it at runtime:
- Azure: `/app/config/appsettings.json`
- Docker Compose: put it in `./data/appsettings.json`; `docker-compose.yaml` mounts it read-only at `/app/appsettings.json`

---

## Windows Deployment

### Publish
This packages the service into a single self-contained `.exe`, so the server does not need the .NET runtime installed. Use either option below.

Option 1: Publish profile (recommended)
- The publish settings are kept in `AemPlatformWellSync/Properties/PublishProfiles/WinX64.pubxml` (`win-x64`, self-contained, single file, no `.pdb`).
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

`appsettings.json` is **not** published. It holds credentials and each server keeps its own copy, so a redeploy never overwrites the server's config.

### Deploy and Register Windows Service
Copy the published files to the target location on the server:
```text
F:\Services\AemPlatformWellSync\
```

First deployment only: copy `appsettings.json.example` to `appsettings.json` in the same folder and fill in the values.
- Set the Serilog file sink `path` to an absolute path, e.g. `F:/Services/AemPlatformWellSync/Logs/worker-.log`. A Windows service starts in `C:\Windows\System32`, so the relative `Logs/worker-.log` would write there.
- Leave `KeyVault.Uri` empty; Key Vault is for Azure only.

Open **PowerShell as Administrator**, then run:
```powershell
sc.exe create AemPlatformWellSync binPath= "F:\Services\AemPlatformWellSync\AemPlatformWellSync.exe" start= auto

# Restart automatically 60 seconds after a crash (failure counter resets after 1 day)
sc.exe failure AemPlatformWellSync reset= 86400 actions= restart/60000/restart/60000/restart/60000
```

When a worker fails, the service exits with code 1, so these recovery actions restart it.

Start the service:

```powershell
Start-Service AemPlatformWellSync
```

Check that it's running:

```powershell
Get-Service AemPlatformWellSync
```

### Upgrade
Stop the service, replace only `AemPlatformWellSync.exe` (keep the server's `appsettings.json`), then start it again:

```powershell
Stop-Service AemPlatformWellSync
# copy the new AemPlatformWellSync.exe into F:\Services\AemPlatformWellSync\
Start-Service AemPlatformWellSync
```

Check the version on the `.exe` (Properties → Details) or in the startup log line.

---

## Notes

This project is intended as a **starter template**, not a complete framework. It compiles and runs successfully as-is, but the services and models included are only examples.

Before using it in a real project, you should:

- Replace the example pieces with your own: `TxnMsg` / `TxnResponse` / `TxnResponsePst`, `TxnService` (endpoint and `RetryPolicies`), `PersistorService` and the `txn` table, and `DemoSyncWorker.SyncAsync`
- Remove the workers, providers and settings you don't use (and their appsettings sections)
- To use Oracle or SQL Server, bind its settings class and register its provider in `Program.cs`, e.g. `services.Configure<OracleSettings>(hostContext.Configuration.GetSection("Oracle"))` and `services.AddSingleton<IOracleService, OracleService>()`
- Add every new setting to `appsettings.json.example` and this README
- Adjust configuration (RabbitMQ, PostgreSQL, Redis) to match your environment

The template is designed to be flexible and adaptable for various backend processing needs.

## Contributor
- Jack of all trades - [Naisu](mailto:khairulzamidi2000@gmail.com)
