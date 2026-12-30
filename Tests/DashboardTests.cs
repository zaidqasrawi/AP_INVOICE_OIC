using Filters = APInvoice.Dashboard.ViewModels.Filters;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text.RegularExpressions;
using APInvoice.Dashboard.Data;
using APInvoice.Dashboard.DTOs;
using APInvoice.Dashboard.Models;
using APInvoice.Dashboard.Services;
using APInvoice.Dashboard.ViewModels;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using Workbook = APInvoice.Dashboard.Services.Workbook;

public sealed class SqlFact : FactAttribute
{
    public SqlFact()
    {
        if (Environment.GetEnvironmentVariable("AP_TEST_SQL") != "local")
            Skip = "Set AP_TEST_SQL=local for an isolated database on local SQL Server.";
    }
}

public sealed class SqlFixture : IAsyncLifetime
{
    public const long Big = 9007199254740993;
    public string Connection { get; private set; } = "";
    public string Root { get; } = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
    public ApplicationDbContext Db() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer(Connection).Options);

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("AP_TEST_SQL") != "local") return;
        var config = new ConfigurationBuilder().AddUserSecrets<Program>().AddEnvironmentVariables().Build();
        var sql = new SqlConnectionStringBuilder(config.GetConnectionString("DefaultConnection"));
        if (!new[] { "localhost", "localhost,1433", "127.0.0.1", "127.0.0.1,1433" }.Contains(sql.DataSource.ToLowerInvariant()))
            throw new InvalidOperationException("Tests require localhost SQL Server.");
        sql.InitialCatalog = "APInvoice_Test_" + Guid.NewGuid().ToString("N");
        sql.AttachDBFilename = "";
        Connection = sql.ConnectionString;
        Console.WriteLine($"Isolated database {sql.InitialCatalog}");
        await using var db = Db();
        await db.Database.EnsureCreatedAsync();
        for (int i = 1; i <= 32; i++)
        {
            db.Add(new ReportInvoice
            {
                InvoiceId = i == 1 ? Big : i,
                InvoiceNum = i == 1 ? "=SUM(1,2)" : $"QA-{i:D3}",
                InvoiceAmount = i == 1 ? 999999999999999.1234m : i + .125m,
                InvoiceCurrencyCode = i % 2 == 0 ? "EUR" : "USD",
                InvoiceDate = new DateTimeOffset(2026, 10, Math.Min(i, 28), 0, 0, 0, TimeSpan.FromHours(3)),
                Attachments = i <= 4 ? [new() { AttachedDocumentId = i }, new() { AttachedDocumentId = i + 20 }] : []
            });
        }
        await db.SaveChangesAsync();
    }
    public Task DisposeAsync() => Task.CompletedTask;
}

public sealed class MockTests
{
    private class Trap : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Calls++;
            throw new Exception();
        }
    }

    [Fact]
    public async Task MockNeverSendsAndRejectsLiveConfiguration()
    {
        var trap = new Trap();
        using var client = new HttpClient(trap);
        var service = new OicService(client, Options.Create(new MockSettings { FailInvoiceIds = [2] }));
        Assert.True((await service.PostInvoiceAsync(new() { InvoiceId = 1 }, default)).Success);
        Assert.False((await service.PostInvoiceAsync(new() { InvoiceId = 2 }, default)).Success);
        var disabled = new OicService(client, Options.Create(new MockSettings { MockMode = false }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => disabled.PostInvoiceAsync(new(), default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.PostInvoiceAsync(new(), new(true)));
        Assert.Equal(0, trap.Calls);
    }
}

public sealed class DashboardTests(SqlFixture fixture) : IClassFixture<SqlFixture>
{
    private static SubmissionService Service(ApplicationDbContext db, long[]? fail = null, IMockGateway? gateway = null)
    {
        var settings = Options.Create(new MockSettings { FailInvoiceIds = fail ?? [], BatchSize = 5 });
        return new(db, gateway ?? new OicService(new HttpClient(), settings), settings, NullLogger<SubmissionService>.Instance);
    }

    [SqlFact]
    public async Task SearchFiltersAndAggregates()
    {
        await using var db = fixture.Db();
        var queries = new InvoiceQueries(db);
        var f = new Filters
        {
            Search = "QA-",
            Attached = true,
            Currency = "EUR",
            From = new(2026, 10, 2),
            To = new(2026, 10, 4),
            Sort = "amount",
            Asc = true
        };
        var page = await queries.BrowseAsync(f, 5, default);
        Assert.Equal([2L, 4], page.Rows.Select(i => i.Id));
        Assert.Equal(4, page.Stats.Files);
        Assert.Equal(2, page.Stats.WithFiles);
        Assert.Equal(new CurrencyTotal("EUR", 6.25m), Assert.Single(page.Stats.Totals));
        Assert.Equal(SqlFixture.Big, (await queries.Invoices(new() { Search = SqlFixture.Big.ToString() }).SingleAsync()).Id);
        var all = await queries.BrowseAsync(new() { Page = 2, Sort = "number", Asc = true, Search = "QA-" }, 5, default);
        Assert.Equal(12, all.Rows.First().Id);
        Assert.Equal(10, all.Rows.Count);
        Assert.Equal(31, all.Stats.Total);
        Assert.Equal(2, all.Stats.Totals.Count);
        Assert.Equal(28, await queries.Invoices(new() { Attached = false }).CountAsync());
        Assert.Equal(32, (await queries.Invoices(new() { Sort = "date" }).FirstAsync()).Id);
    }

    [SqlFact]
    public async Task BatchDeduplicatesSkipsMissingAndRetriesOnlyFailures()
    {
        await using var db = fixture.Db();
        var service = Service(db, [5]);
        Assert.Equal(new BatchResult(1, 1, 1), await service.SubmitAsync([5, 6, 6, 888], default));
        var queries = new InvoiceQueries(db);
        var f = new Filters { Status = Posting.Failed, Search = "QA-005", Sort = "status" };
        var failed = await queries.BrowseAsync(f, 5, default);
        Assert.Equal(5, Assert.Single(failed.Rows).Id);
        Assert.Equal(new BatchResult(1, 0, 1), await Service(db).SubmitAsync([5, 6], default));
        Assert.Empty(await queries.Invoices(f).ToListAsync());
        Assert.Equal(2, await queries.History(new(), 5).CountAsync());
        var history = await queries.LogsAsync(new() { Status = Posting.Failed, Mock = true, Search = "QA-005" }, null, default);
        Assert.Equal(Posting.SimulatedError, Assert.Single(history.Rows).Error);
        Assert.Equal(new BatchResult(0, 0, 2), await service.SubmitAsync([5, 6], default));
    }

    [SqlFact]
    public async Task RejectsInvalidOrOversizeBatches()
    {
        await using var db = fixture.Db();
        foreach (long[] bad in new long[][] { [], [0], [-1, 3], [1, 2, 3, 4, 5, 6] })
            await Assert.ThrowsAsync<ArgumentException>(() => Service(db).SubmitAsync(bad, default));
    }

    [SqlFact]
    public async Task ConcurrentClaimsAndFilteredIndex()
    {
        await using var a = fixture.Db();
        await using var b = fixture.Db();
        var results = await Task.WhenAll(Service(a).SubmitAsync([7, 8], default), Service(b).SubmitAsync([7, 9], default));
        Assert.Equal(3, results.Sum(r => r.Received));
        Assert.Equal(1, results.Sum(r => r.Skipped));
        Assert.Single(await a.InvoicePostLogs.Where(l => l.InvoiceId == 7).ToListAsync());
        a.Add(new InvoicePostLog { InvoiceId = 7, IsMock = true, BlocksRetry = true, CreatedAt = DateTimeOffset.UtcNow });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => a.SaveChangesAsync());
        Assert.True(error.InnerException is SqlException { Number: 2601 or 2627 });
    }

    [SqlFact]
    public async Task RecoveryTouchesOnlyExpiredActiveMocksAndRedacts()
    {
        await using var db = fixture.Db();
        foreach (var (id, mock, minutes) in new[] { (10, true, 30), (10, false, 30), (11, true, 0) })
            db.Add(new InvoicePostLog
            {
                InvoiceId = id,
                IsMock = mock,
                BlocksRetry = true,
                Status = Posting.Processing,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-minutes),
                RequestPayload = """{"token":"secret","invoiceId":10}"""
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(1, await Service(db).RecoverAsync(default));
        var rows = await db.InvoicePostLogs.AsNoTracking().Where(l => l.InvoiceId == 10 || l.InvoiceId == 11).ToListAsync();
        var recovered = Assert.Single(rows, l => !l.BlocksRetry);
        Assert.Equal(Posting.Failed, recovered.Status);
        Assert.Equal(2, rows.Count(l => l.Status == Posting.Processing));
        var detail = await new InvoiceQueries(db).LogAsync(recovered.LogId, default);
        Assert.DoesNotContain("secret", detail!.Request);
        Assert.Contains("invoiceId", detail.Request);
        Assert.Equal(new BatchResult(1, 0, 1), await Service(db).SubmitAsync([10, 11], default));
    }

    private class Broken : IMockGateway
    {
        public Task<InvoicePostResponse> PostInvoiceAsync(InvoicePostRequest request, CancellationToken ct)
        {
            if (request.InvoiceId == 12) throw new Exception("sensitive");
            return Task.FromResult(new InvoicePostResponse { Success = true, Status = Posting.Received, InvoiceId = 14 });
        }
    }

    [SqlFact]
    public async Task ExceptionsAndMismatchesDoNotAbortBatch()
    {
        await using var db = fixture.Db();
        Assert.Equal(new BatchResult(1, 2, 0), await Service(db, gateway: new Broken()).SubmitAsync([12, 13, 14], default));
        var errors = await db.InvoicePostLogs.Where(l => l.InvoiceId == 12 || l.InvoiceId == 13).ToListAsync();
        Assert.All(errors, l => { Assert.False(l.BlocksRetry); Assert.DoesNotContain("sensitive", l.ErrorMessage); });
    }

    private sealed class CancelAfterClaim(CancellationTokenSource cancellation) : IMockGateway
    {
        public Task<InvoicePostResponse> PostInvoiceAsync(InvoicePostRequest request, CancellationToken ct)
        {
            cancellation.Cancel();
            return Task.FromCanceled<InvoicePostResponse>(ct);
        }
    }

    [SqlFact]
    public async Task CancellationReleasesClaimBeforeReturning()
    {
        await using var db = fixture.Db();
        using var source = new CancellationTokenSource();
        var service = Service(db, gateway: new CancelAfterClaim(source));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SubmitAsync([15], source.Token));
        var log = await db.InvoicePostLogs.AsNoTracking().SingleAsync(l => l.InvoiceId == 15);
        Assert.Equal(Posting.Failed, log.Status);
        Assert.Equal(Posting.Interrupted, log.ErrorMessage);
        Assert.False(log.BlocksRetry);
        Assert.NotNull(log.CompletedAt);
        Assert.Equal(new BatchResult(1, 0, 0), await Service(db).SubmitAsync([15], default));
    }

    [SqlFact]
    public async Task HistoryExportWithholdsPayloadsAndFreeText()
    {
        await using var db = fixture.Db();
        db.Add(new InvoicePostLog
        {
            InvoiceId = 18,
            IsMock = false,
            RequestPayload = "private request",
            ResponsePayload = "private response",
            ErrorMessage = "private error",
            CreatedAt = DateTimeOffset.UtcNow,
            Status = "Unconfirmed"
        });
        await db.SaveChangesAsync();
        var rows = new InvoiceQueries(db).History(new() { Mock = false }, 18);
        var data = await Workbook.History(rows.AsAsyncEnumerable(), default);
        using var book = SpreadsheetDocument.Open(new MemoryStream(data), false);
        var sheet = book.WorkbookPart!.WorksheetParts.Single().Worksheet!;
        Assert.Equal(2, sheet.Descendants<Row>().Count());
        Assert.Contains("QA-018", sheet.InnerText);
        Assert.DoesNotContain("private", sheet.InnerText);
        Assert.Contains("Error details withheld", sheet.InnerText);
    }

    [SqlFact]
    public async Task WorkbookIsLiteralFilteredAndExact()
    {
        await using var db = fixture.Db();
        var data = await Workbook.Invoices(new InvoiceQueries(db).Invoices(new() { Search = "=SUM" }).AsAsyncEnumerable(), default);
        using var book = SpreadsheetDocument.Open(new MemoryStream(data), false);
        Assert.Empty(new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(book));
        var sheet = book.WorkbookPart!.WorksheetParts.Single().Worksheet!;
        Assert.Empty(sheet.Descendants<CellFormula>());
        var values = sheet.Descendants<Row>().Last().Elements<Cell>().Select(c => c.InnerText).ToArray();
        Assert.Equal(2, sheet.Descendants<Row>().Count());
        Assert.Contains("9007199254740993", values);
        Assert.Contains("999999999999999.1234", values);
        Assert.Contains("=SUM(1,2)", values);
    }

    [SqlFact]
    public async Task DashboardOpensDirectlyAndPostsRequireAntiforgery()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseContentRoot(fixture.Root).UseEnvironment("Development")
                .UseSetting("ConnectionStrings:DefaultConnection", fixture.Connection));
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(new SqlConnectionStringBuilder(fixture.Connection).InitialCatalog, db.Database.GetDbConnection().Database);

        var response = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Invoice dashboard", html);
        Assert.DoesNotContain("Sign in", html);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Account/Login")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Users")).StatusCode);
        Assert.Contains("Attachment metadata", await client.GetStringAsync("/Invoice/Details/2"));
        Assert.Contains("Check filters", await client.GetStringAsync("/?size=0"));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/Invoice/PostInvoice/17", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/Invoice/Bulk", null)).StatusCode);

        var token = Regex.Match(html, """name="__RequestVerificationToken" type="hidden" value="([^"]+)""").Groups[1].Value;
        Assert.NotEmpty(token);
        var form = new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["ids"] = "invalid" };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/Invoice/Bulk", new FormUrlEncodedContent(form))).StatusCode);
        form["ids"] = "17";
        form["returnUrl"] = "https://example.org/";
        var bulk = await client.PostAsync("/Invoice/Bulk", new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.Redirect, bulk.StatusCode);
        Assert.Equal("/", bulk.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Invoice/PostInvoice/16", new FormUrlEncodedContent(form))).StatusCode);
        Assert.Contains("QA-017", await client.GetStringAsync("/Invoice/Logs/17"));
        Assert.Contains("QA-016", await client.GetStringAsync("/Invoice/History?search=QA-016"));
        foreach (var url in new[] { "/Invoice/Export", "/Invoice/ExportHistory" })
            Assert.Equal(Workbook.Mime, (await client.GetAsync(url)).Content.Headers.ContentType!.MediaType);
    }
}
