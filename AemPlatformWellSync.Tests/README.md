# AemPlatformWellSync.Tests

Unit tests for AemPlatformWellSync, written with xUnit and hand-written fakes (no mocking library).
Folders match the app: the tests for `Services/SyncService.cs` are in `Services/SyncServiceTests.cs`. Shared fakes and sample data are in `TestData.cs`.

Run from the repository root:

```powershell
dotnet test AemPlatformWellSync.slnx
```

The tests need no SQL Server, no AEM API access and no `appsettings.json`.

Not unit tested: `Providers/`, `Migrations/` and `Program.cs`. They need a real SQL Server or a running host.

## Services

### SyncServiceTests

Uses fake login and API services, and an in-memory SQLite database built from the real `AppDbContext`. SQLite is not SQL Server, so SQL Server-specific behaviour is not covered.

| Test | What it checks |
|------|----------------|
| `TokenFromLogin_IsPassedToTheApi` | The token from the login is the one used for the download |
| `NewRecords_AreInsertedWithAllValues` | New platforms and wells are inserted with every value |
| `SameDataTwice_IsUnchanged` | Running twice with the same data changes nothing and adds no duplicates |
| `ExistingIds_AreUpdated_AndNewIdsInserted` | Existing IDs are updated and new IDs inserted in the same run, with correct counts |
| `WellMovedToAnotherPlatform_IsUpdated` | A well whose `platformId` changed is moved to the new platform |
| `RowsNoLongerInTheResponse_AreKept` | Rows missing from the response are not deleted |
| `SameIdTwiceInOneResponse_IsStoredOnce_LastValueWins` | A repeated ID is stored once, with the last value |
| `EmptyResponse_ChangesNothing` | An empty list changes nothing |
| `MissingKeys_KeepStoredValues` | Keys missing from the response keep the stored values |
| `MissingKeys_OnNewRecords_AreStoredAsNull` | Keys missing from a new record are stored as `NULL` |
| `WellWithoutPlatformId_UsesThePlatformItIsNestedUnder` | A well without `platformId` belongs to the platform that contains it |
| `PlatformWithoutValidId_IsSkipped_WithItsWells` | A platform with ID `null`, `0` or `-1` is skipped with its well; the others are saved |
| `WellWithoutValidId_IsSkipped` | A well with ID `null`, `0` or `-1` is skipped; the others are saved |
| `NullEntriesInTheLists_AreSkipped` | `null` entries in the platform or well list are skipped |
| `WellOfUnknownPlatform_IsSkipped` | A well whose platform does not exist anywhere is skipped |
| `WellOfPlatformOnlyInTheDatabase_IsStored` | A well can belong to a platform that is in the database but not in the response |
| `LoginFails_ApiIsNotCalled` | No download and no changes when the login fails |
| `DownloadFails_StoredDataIsUntouched` | Stored data stays the same when the download fails |
| `SavingAWellFails_PlatformsAreRolledBackToo` | If a well cannot be saved, the platforms from the same run are not saved either |

### AuthServiceTests

| Test | What it checks |
|------|----------------|
| `ValidLogin_ReturnsToken` | The token is read from the JSON string in the response |
| `Login_PostsCredentialsToLoginPath` | `POST` to `LoginPath` with `username` and `password` in the body |
| `EmptyToken_Throws` | An empty or blank token is an error |
| `RejectedLogin_Throws` | HTTP 401 gives `Authentication failed: HTTP 401 Unauthorized.` |

### PlatformWellApiServiceTests

| Test | What it checks |
|------|----------------|
| `Request_UsesConfiguredPathAndBearerToken` | `GET` to the configured path (Actual and Dummy) with the bearer token |
| `Response_IsMappedToPlatformsWithNestedWells` | Every platform and well value is read from the JSON |
| `MissingKeys_BecomeNull_AndNewKeysAreIgnored` | Missing keys become `null`, unknown keys are ignored |
| `ErrorStatus_Throws` | HTTP 500 gives `GetPlatformWell failed: HTTP 500 Internal Server Error.` |

## Workers

### SyncWorkerTests

Starts the real worker with fake services. Every failure must also stop the application, so the process never hangs.

| Test | What it checks |
|------|----------------|
| `BeforeRunning_ExitCodeIsFailure` | The exit code is `1` until a sync completes |
| `Success_MigratesThenSyncsOnce_AndStopsWithExitCode0` | Migrates first, syncs once, stops the application with exit code `0` |
| `MigrationFails_SyncIsNotStarted` | No sync after a failed migration; exit code `1` |
| `ApiError_IsLoggedAsOneMessage_AndStopsWithExitCode1` | An API error is logged as one Error message without a stack trace |
| `DatabaseError_IsLoggedWithException_AndStopsWithExitCode1` | A failed save or a lost connection is logged as Error with the exception |
| `UnexpectedError_IsLoggedAsCritical_AndStopsWithExitCode1` | Any other exception is logged as Critical |
| `StoppedWhileSyncing_IsLoggedAsCancelled_AndExitCodeIs1` | Stopping during a sync is logged as a warning; exit code `1` |

## Utils

### HttpClientUtilTests

| Test | What it checks |
|------|----------------|
| `Success_ReturnsDeserializedBody` | A valid JSON body is returned as an object |
| `UnexpectedCasingOrProperties_AreTolerated` | Different key casing and unknown keys do not break reading |
| `ErrorStatus_ThrowsWithStatusCode` | HTTP 401, 404 and 500 are errors, even with a valid body |
| `NullBody_Throws` | A `null` body is an error |
| `UnreadableBody_Throws` | An empty body, HTML, cut-off JSON and the wrong JSON shape are errors |
| `WrongValueType_NamesTheProperty` | Text in a number field is an error that names the field (`$.id`) |
| `NetworkError_ThrowsWithOriginalMessage` | A connection error keeps the original message and exception |
| `Timeout_ThrowsWithConfiguredSeconds` | A timeout gives `no response within 30 seconds.` |
| `CancelledByCaller_IsNotReportedAsApiError` | Stopping the service is not reported as an API error |
