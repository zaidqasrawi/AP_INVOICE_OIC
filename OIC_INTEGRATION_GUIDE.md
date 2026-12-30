# OIC integration guide

## Follow one request

1. [Views/Invoice/Index.cshtml](Views/Invoice/Index.cshtml) and [Views/Invoice/_Actions.cshtml](Views/Invoice/_Actions.cshtml) post selected IDs to MVC. The browser sends strings so BIGINT values survive JavaScript unchanged. Forms include anti-forgery tokens.
2. [Controllers/InvoiceController.cs](Controllers/InvoiceController.cs) handles `PostInvoice` and `Bulk`. Both call the same `Submit` method. The browser supplies IDs only. SQL Server supplies the invoice fields.
3. [Services/SubmissionService.cs](Services/SubmissionService.cs) validates and deduplicates IDs in `SubmitAsync`. For each eligible invoice, `AttemptAsync` builds the request, saves a blocking Processing log, calls the gateway and conditionally saves the result. Concurrent attempts for the same invoice and mode compete for the SQL unique index.
4. [Services/OicService.cs](Services/OicService.cs) implements `IMockGateway.PostInvoiceAsync(InvoicePostRequest invoice, CancellationToken token)`. It returns a local `Task<InvoicePostResponse>`. The registered HttpClient has no endpoint and the method contains no HTTP send call.
5. [Services/InvoiceQueries.cs](Services/InvoiceQueries.cs) projects the dashboard and history. `LogAsync` shows only allowed mock payload fields and withholds live payloads. [Services/Workbook.cs](Services/Workbook.cs) excludes payloads from exports.

Only a successful response with a matching invoice ID and status `MockReceived` counts as a successful simulation. `MockFailed` releases the block for a manual retry. `RecoverAsync` in SubmissionService handles expired mock claims. A background worker runs this check once per minute and on startup.

## Current DTOs

These fields describe the local demo. Confirm the actual OIC contract with the integration owner before mapping a live request. The log serializer uses `JsonSerializerOptions.Web` and camelCase names.

[DTOs/InvoicePostRequest.cs](DTOs/InvoicePostRequest.cs)

| JSON field | C# property and type | Source |
|---|---|---|
| invoiceId | InvoiceId, long | External SQL invoice key |
| invoiceNum | InvoiceNum, string | SQL invoice number |
| invoiceDate | InvoiceDate, string | Stored calendar date formatted yyyy-MM-dd |
| invoiceAmount | InvoiceAmount, decimal | SQL amount with four decimal places |
| invoiceCurrencyCode | InvoiceCurrencyCode, string | SQL currency code |

[DTOs/InvoicePostResponse.cs](DTOs/InvoicePostResponse.cs)

| JSON field | C# property and type | Meaning in this demo |
|---|---|---|
| success | Success, bool | Simulator result |
| invoiceId | InvoiceId, long | ID echoed for comparison |
| status | Status, string | MockReceived or MockFailed |
| message | Message, string | Simulated acknowledgement or failure |

The current DTO does not include suppliers, invoice lines, attachment content or Fusion transaction references. Confirm number precision, date semantics and how OIC preserves 64-bit IDs when agreeing on the contract.

## Configuration

[Program.cs](Program.cs) registers EF Core and the typed HttpClient. [appsettings.json](appsettings.json) contains the non-secret defaults. `MockSettings` is in [Services/OicService.cs](Services/OicService.cs). Use User Secrets or environment variables for private configuration.

| Key | Current value or source | Behavior |
|---|---|---|
| ConnectionStrings:DefaultConnection | User Secrets or ConnectionStrings__DefaultConnection | Existing SQL Server database |
| OIC:MockMode | true | Startup rejects false |
| OIC:Endpoint | Empty | Startup rejects nonempty values |
| OIC:BatchSize | 50 | Maximum unique IDs, 1–100 |
| OIC:TimeoutSeconds | 30 | Client timeout and per-attempt deadline, 1–60 seconds |
| OIC:StaleMinutes | 10 | Mock recovery threshold, 2–1440 minutes |
| OIC:FailInvoiceIds | Empty array | Positive IDs that simulate a failed response |

For example, `OIC__FailInvoiceIds__0` sets the first item through an environment variable. Removing it and restarting allows the same invoice to succeed on retry. Changing configuration cannot enable live transport.

## SQL Server mappings

[Data/ApplicationDbContext.cs](Data/ApplicationDbContext.cs) maps the three existing dbo tables. The application does not run migrations. The owner's future BI Publisher → OIC → SQL Server flow supplies the two report tables. The app reads them and writes integration attempts to the log table.

| Table and model | Keys and columns |
|---|---|
| [ReportInvoices](Models/ReportInvoice.cs) | InvoiceId BIGINT external primary key, InvoiceNum NVARCHAR(100), InvoiceDate DATETIMEOFFSET(3), InvoiceAmount DECIMAL(19,4), InvoiceCurrencyCode NVARCHAR(3) |
| [ReportInvoiceAttachments](Models/ReportInvoiceAttachment.cs) | Composite primary key (InvoiceId, AttachedDocumentId), both BIGINT. Nullable DocumentId BIGINT, EntityName NVARCHAR(100), AttachmentDate DATETIMEOFFSET(3), AttachmentCreatedBy NVARCHAR(255) |
| [InvoicePostLogs](Models/InvoicePostLog.cs) | LogId BIGINT IDENTITY primary key, InvoiceId BIGINT, RequestPayload NVARCHAR(MAX), Status NVARCHAR(30), IsMock BIT, BlocksRetry BIT, CreatedAt DATETIMEOFFSET(3). Nullable ResponsePayload and ErrorMessage NVARCHAR(MAX), CompletedAt DATETIMEOFFSET(3) |

Both child tables reference ReportInvoices.InvoiceId. Preserve `UX_InvoicePostLogs_Active` on (InvoiceId, IsMock) with filter `[BlocksRetry] = 1`. It prevents simultaneous blocking attempts within a mode. It cannot establish whether a remote financial transaction succeeded.

## Files to revisit when you implement OIC

| Future task | Exact change location |
|---|---|
| Inbound report data | Keep the current [Data/ApplicationDbContext.cs](Data/ApplicationDbContext.cs) and models if the feed populates the existing schema. The dashboard needs no synchronization job. |
| Agree on the transport contract | Review [DTOs/InvoicePostRequest.cs](DTOs/InvoicePostRequest.cs), [DTOs/InvoicePostResponse.cs](DTOs/InvoicePostResponse.cs) and the request mapping in [Services/SubmissionService.cs](Services/SubmissionService.cs). Keep independent transport DTOs if the approved contract differs. |
| Implement the outbound client | Use [Services/OicService.cs](Services/OicService.cs) as the boundary. Keep simulation separate. Add the approved HTTP method, endpoint path, authentication, cancellation and response checks only after the contract exists. |
| Register and configure it | Update [Program.cs](Program.cs) and [appsettings.json](appsettings.json) together. Review startup guards and HttpClient registration. Keep credentials out of source, payloads and logs. |
| Define financial outcomes | In [Services/SubmissionService.cs](Services/SubmissionService.cs), separate live claims from mock claims and implement approved status mapping and reconciliation. A timeout after sending can mean an unknown result. Keep that attempt blocked until reconciled. Never apply mock recovery or automatic resubmission to live requests. |
| Expose any future live workflow | Review access controls in [Program.cs](Program.cs) and [Controllers/InvoiceController.cs](Controllers/InvoiceController.cs) before exposing real financial actions. Update [Services/InvoiceQueries.cs](Services/InvoiceQueries.cs), [ViewModels/Reports.cs](ViewModels/Reports.cs), [Views/Shared/_Layout.cshtml](Views/Shared/_Layout.cshtml), [Views/Invoice](Views/Invoice), [wwwroot/js/site.js](wwwroot/js/site.js) and [Services/Workbook.cs](Services/Workbook.cs) to distinguish mock and confirmed live outcomes. |
| Verify the boundary | Extend [Tests/DashboardTests.cs](Tests/DashboardTests.cs) with contract fixtures, duplicate protection, uncertain responses, redaction and reconciliation. Retain the mock test that counts outbound HTTP calls. |

This build includes no Oracle credentials, Connectivity Agent setup, report synchronization, OIC endpoint or Fusion posting implementation.
