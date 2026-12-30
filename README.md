# AP Invoice Dashboard

A local .NET 11 MVC demo for reading invoices from SQL Server and simulating an integration request. The dashboard opens directly without a sign-in. All submissions are mock only.

## Start

1. Start Docker Desktop and make sure your existing SQL Server container with `APInvoiceDB` is running. Check with `docker ps`.
2. Use the existing `ConnectionStrings:DefaultConnection` in .NET User Secrets. On a new machine you can supply it temporarily in zsh instead. Skip this step if the secret is already configured.

   ```sh
   read -rs 'ConnectionStrings__DefaultConnection?SQL Server connection string: '
   export ConnectionStrings__DefaultConnection
   ```

3. From the directory containing `APInvoice.Dashboard.csproj`, run these commands with the .NET 11 SDK.

   ```sh
   dotnet restore
   dotnet run --launch-profile http
   ```

4. Open [http://localhost:5080](http://localhost:5080). Press Ctrl+C in the server terminal to stop it.

No migrations, account setup or Identity tables are required. The app binds to loopback only. Anyone with local access can view invoices, export data and create mock logs. Keep this demo off public networks and shared tunnels.

## Try it

- **Dashboard** shows totals for all matching invoices, grouped by currency. Use the filters, click column headings to sort, or choose Details to see attachment metadata.
- **Mock POST** simulates one request. Select eligible rows for a batch of up to 50 by default. Successful simulations remain blocked. Failed attempts can be retried.
- **Integration History** lists attempts. Click a log ID for redacted request and response fields. Excel exports use the active filters across all pages. IDs and four-place amounts are stored as literal text to preserve precision.
- To demonstrate a failure, set `OIC__FailInvoiceIds__0` to an eligible test invoice ID before starting the app. Stop the app, run `unset OIC__FailInvoiceIds__0`, restart and choose **Retry**.

Mock runs write to `dbo.InvoicePostLogs`. At startup and once a minute, the app marks expired, unfinished mock attempts as failed. It never automatically resubmits them or updates live attempts.

[OIC integration guide](OIC_INTEGRATION_GUIDE.md) · [Tests](TESTING.md) · [Desktop preview](docs/desktop.png) · [Mobile preview](docs/mobile.png)
