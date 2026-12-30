using APInvoice.Dashboard.Services;
using APInvoice.Dashboard.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace APInvoice.Dashboard.Controllers;

public class InvoiceController(InvoiceQueries queries, SubmissionService submissions) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] Filters f, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("InvalidFilters");
        return View(await queries.BrowseAsync(f, submissions.Limit, ct));
    }

    // Keep bookmarked invoice URLs working after merging the two pages.
    [HttpGet]
    public IActionResult Invoices() => LocalRedirect("/" + Request.QueryString);

    [HttpGet]
    public async Task<IActionResult> Details(long id, CancellationToken ct) =>
        await queries.DetailAsync(id, ct) is { } detail ? View(detail) : NotFound();

    [HttpGet]
    public async Task<IActionResult> History([FromQuery] Filters f, CancellationToken ct) =>
        ModelState.IsValid ? View(await queries.LogsAsync(f, null, ct)) : View("InvalidFilters");

    [HttpGet]
    public async Task<IActionResult> Logs(long id, [FromQuery] Filters f, CancellationToken ct) =>
        ModelState.IsValid ? View(await queries.LogsAsync(f, id, ct)) : View("InvalidFilters");

    [HttpGet]
    public async Task<IActionResult> Log(long id, CancellationToken ct) =>
        await queries.LogAsync(id, ct) is { } log ? View(log) : NotFound();

    [HttpGet]
    public async Task<IActionResult> Export([FromQuery] Filters f, CancellationToken ct) =>
        ModelState.IsValid ? File(await Workbook.Invoices(queries.Invoices(f).AsAsyncEnumerable(), ct),
            Workbook.Mime, "Invoices.xlsx") : View("InvalidFilters");

    [HttpGet]
    public async Task<IActionResult> ExportHistory(long? id, [FromQuery] Filters f, CancellationToken ct) =>
        ModelState.IsValid ? File(await Workbook.History(queries.History(f, id).AsAsyncEnumerable(), ct),
            Workbook.Mime, "History.xlsx") : View("InvalidFilters");

    [HttpPost]
    public Task<IActionResult> PostInvoice(long id, string? returnUrl, CancellationToken ct) =>
        Submit([id], returnUrl, ct);

    [HttpPost]
    public Task<IActionResult> Bulk([FromForm] long[] ids, string? returnUrl, CancellationToken ct) =>
        Submit(ids, returnUrl, ct);

    private async Task<IActionResult> Submit(long[] ids, string? returnUrl, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest("Check the selected invoice IDs.");
        try
        {
            var result = await submissions.SubmitAsync(ids, ct);
            TempData[result.Failed + result.Skipped > 0 ? "Warning" : "Success"] = result.ToString();
        }
        catch (ArgumentException ex) when (ex.ParamName == "input")
        {
            return BadRequest($"Choose 1 to {submissions.Limit} valid invoice IDs.");
        }
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }
}
