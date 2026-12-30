# Testing

Run from the project directory with the .NET 11 SDK.

```sh
dotnet restore
dotnet build -c Release --no-restore
AP_TEST_SQL=local dotnet test -c Release --no-build --logger "console;verbosity=normal"
```

For the full suite, the SQL connection in User Secrets or `ConnectionStrings__DefaultConnection` must point to localhost or 127.0.0.1, optionally with port 1433. The test principal needs permission to create a database. The fixture replaces the catalog with a fresh `APInvoice_Test_<GUID>` before opening a connection. It creates only the three mapped invoice tables and synthetic data. It never drops databases. Without `AP_TEST_SQL=local`, the ten SQL tests are skipped and the mock gateway test still runs.

## Latest verification

Restore succeeded. The Release build produced zero warnings and zero errors. All 11 tests passed, with no skips. Coverage includes direct dashboard access, absence of account pages, anti-forgery protection, validation, SQL filtering and paging, currency totals, attachment counts, failed retries, mixed batches, concurrent duplicates, SQL filtered index enforcement, cancellation, stale mock recovery, Excel precision, redaction and zero mock HTTP calls.

Chromium checks at 1440 × 900, 390 × 844 and 1280 × 850 exercised the dashboard, ID search above the JavaScript safe integer range, select all, cancel and confirm, mock submission, details, log navigation, retry, sorting, pagination and Excel download. These checks used the same isolated database as the tests, `APInvoice_Test_af035e187a374ab0835ee62ac1413917`. The database remains available for inspection.

With the existing application connection, GET requests to the dashboard and history returned 200 directly. The removed sign-in and users pages returned 404. The server listened only on 127.0.0.1 and ::1 at port 5080.

No applicable automated test was blocked. No Oracle endpoint was contacted. Live integration is outside this demo.
