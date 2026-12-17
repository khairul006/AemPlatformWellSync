# Release Notes

## Version 1.0.0 - [Release Date: 2026-12-04]

The first versioned release of the worker template, brought in line with the structure of Teras.Lp.Mbb.Client.

### ✨ Features

- **Solution layout**: The worker lives in its own `AemPlatformWellSync/` folder under `AemPlatformWellSync.sln`, so a test project (`AemPlatformWellSync.Tests/`) can sit next to it. `dotnet new AemPlatformWellSync` now creates the whole solution, and the template is marked as a solution template (`tags.type: solution`) so Visual Studio does not add its own `.sln` next to it.
- **Azure Key Vault**: Secrets load from Key Vault when `KeyVault:Uri` is set. A secret named `PostgreSQL--Password` overrides `PostgreSQL:Password`.
- **Worker switches**: `ClientWorker` and `PersistorWorker` run only when `RabbitMQ:Default:Queues:<Key>:Enabled` (`Client`, `Persistor`) is `true`. `DemoSyncWorker` runs only when `Application:DemoSync:SyncEnabled` is `true`.
- **Timer worker**: `DemoWorker` is renamed `DemoSyncWorker` and follows the timer pattern of Teras.Lp.Mbb.Client's `FarePromoSyncWorker`. It runs once at startup, then every `Application:DemoSync:SyncInterval`. A failed run is logged and the next tick tries again.
- **Persistor worker**: Consumes `TXN.RESPONSE` (the results `TxnService` publishes) and saves each one to the `txn` table with an upsert on `transaction_id`, so a re-delivered message updates the row instead of duplicating it. Database errors retry after 30 seconds, 5 minutes and 30 minutes, then the message is dropped. Create the table with `AemPlatformWellSync/Seed/txn.sql`.
- **Windows publish profile**: `WinX64.pubxml` builds one self-contained `.exe`. Run `dotnet publish AemPlatformWellSync/AemPlatformWellSync.csproj -p:PublishProfile=WinX64`.
- **Docker**: `Dockerfile`, `.dockerignore` and `docker-compose.yaml`. `appsettings.json` is never baked into the image; it is mounted at runtime.

### 🔧 Changes

- **Exit codes**: The service exits with code 1 when the config file is missing, startup fails or a worker fails, so Docker, Azure and Windows service recovery can restart it.
- **Elasticsearch client**: `ElasticSearchService` now implements `IElasticSearchService` and is registered only as a typed `HttpClient`. The extra singleton registration, which kept one `HttpClient` forever, is removed.
- **Workers**: Queue workers wait with `Task.Delay(Timeout.Infinite)` instead of waking every second, and no longer dispose the shared `IRabbitMQService` when they stop.
- **Logging**: The consumed message body is logged at Debug instead of Information.
- **Publish**: `appsettings.json` is no longer copied to the publish folder; `appsettings.json.example` is shipped instead.
- **Version**: The app version is `<Version>` in `AemPlatformWellSync.csproj` and is logged at startup.
- **TxnService example**: `TxnService` is now a plain example with no business rules. It posts the consumed `TxnMsg` to `{Application:ApiUrl}/transactions`, publishes the message and response to the `Persistor` exchange, and retries by response code (`BUSY`, `TIMEOUT`). The MBB payload, signing/encryption, fare lookup and Redis/Postgres account lookup are removed, along with their models (`TxnLPPMsg`, `TxnLPPMBBPayload`, `TxnLPPMBBRequest`, `TxnLPPMBBResponse`, `TxnMBBResponsePst`, `PostFareModels`), `TransactionUtil` and `SecuritySettings`. `ClientWorker` no longer connects to Redis.
- **PersistorService example**: `PersistorService` saves `TxnResponsePst` into the small `txn` table instead of the MBB-shaped `table_demo` insert, whose update clause pointed at another table (`alpr_txn`) and failed. The `DemoModel` it used is removed.
- **DemoRetry removed**: `DemoRetryWorker`, `DemoRetryService` and `IDemoRetryService` are removed. `ClientWorker` and `PersistorWorker` now show the queue consumer and retry pattern, with capped retries; the demo retried every 60 seconds forever.
- **Cleanup**: Unused `using` lines and the unused `PostgresResult` model are removed.
- **TxnService HTTP timeout**: Calls to `Application:ApiUrl` time out after 30 seconds instead of the default 100.

### 🐛 Fixes

- **Generated solutions**: A solution created with `dotnet new AemPlatformWellSync` no longer contains a copy of `.template.config/`, and never contains the local `appsettings.json`, `bin/`, `obj/`, `Logs/` or `publish/`.

- **Retry queues**: A retry queue that fails to be created now stops startup. Before, the worker kept consuming and RabbitMQ silently dropped every message retried into the missing queue.
- **Elasticsearch errors**: The HTTP status is checked before the body is parsed, so a proxy error page no longer hides the status code. Wrapped exceptions keep the original as `InnerException`, and `UpdateDocumentAsync` now passes the cancellation token.
- **TLS check**: `Application.IgnoreServerCert` now defaults to `false`. Before, leaving it out of appsettings turned off certificate checks on `Application:ApiUrl`.
- **Date format**: `CanonicalDateTimeOffsetConverter` writes dates with the invariant culture, so the output no longer depends on the server's regional settings.

### ⚙️ Config (`appsettings.json`)

- Add `KeyVault.Uri` and `KeyVault.ClientId` (leave empty outside Azure).
- Add `RabbitMQ.Default.Queues.Client` and `RabbitMQ.Default.Queues.Persistor`, each with `Enabled`, `QueueName` and `Prefetch`.
- Remove `RabbitMQ.Default.Queues.DemoRetry` and `RabbitMQ.Default.Queues.Lookup`.
- Add `RabbitMQ.Default.Exchanges.Persistor` (`ExchangeName`, `ExchangeType`, `RoutingKey`), where `TxnService` publishes results.
- Replace `Application.RedisKeyLookup` with `Application.ApiUrl` and `Application.IgnoreServerCert`.
- Add `Application.DemoSync.SyncEnabled: true` and `Application.DemoSync.SyncInterval: "00:01:00"`.
