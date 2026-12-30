using APInvoice.Dashboard.Data;
using APInvoice.Dashboard.Models;
using APInvoice.Dashboard.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace APInvoice.Dashboard.Services;

public class InvoiceQueries(ApplicationDbContext db)
{
    private IQueryable<InvoiceRow> Rows => db.ReportInvoices.AsNoTracking().Select(i => new InvoiceRow
    {
        Id = i.InvoiceId,
        Number = i.InvoiceNum,
        Date = i.InvoiceDate,
        Amount = i.InvoiceAmount,
        Currency = i.InvoiceCurrencyCode,
        Attachments = i.Attachments.Count(),
        Status = i.PostLogs.Where(l => l.IsMock).OrderByDescending(l => l.BlocksRetry)
            .ThenByDescending(l => l.LogId).Select(l => l.Status).FirstOrDefault() ?? Posting.Pending
    });

    public IQueryable<InvoiceRow> Invoices(Filters f)
    {
        var q = Rows;
        if (f.Search?.Trim() is { Length: > 0 } search)
        {
            var numeric = long.TryParse(search, out var id);
            q = q.Where(i => i.Number.Contains(search) || (numeric && i.Id == id));
        }
        if (f.Currency != null) q = q.Where(i => i.Currency == f.Currency);
        if (f.Status != null) q = q.Where(i => i.Status == f.Status);
        if (f.Attached is bool has) q = q.Where(i => (i.Attachments > 0) == has);
        if (f.From is { } start) q = q.Where(i => i.Date.Date >= start.ToDateTime(TimeOnly.MinValue));
        if (f.To is { } end) q = q.Where(i => i.Date.Date <= end.ToDateTime(TimeOnly.MinValue));
        var sorted = f.Sort switch
        {
            "amount" => f.Asc ? q.OrderBy(i => i.Amount) : q.OrderByDescending(i => i.Amount),
            "number" => f.Asc ? q.OrderBy(i => i.Number) : q.OrderByDescending(i => i.Number),
            "status" => f.Asc ? q.OrderBy(i => i.Status) : q.OrderByDescending(i => i.Status),
            _ => f.Asc ? q.OrderBy(i => i.Date) : q.OrderByDescending(i => i.Date)
        };
        return sorted.ThenByDescending(i => i.Id);
    }

    private static IQueryable<LogRow> Project(IQueryable<InvoicePostLog> logs) => logs.Select(l => new LogRow
    {
        Id = l.LogId,
        InvoiceId = l.InvoiceId,
        Number = l.Invoice.InvoiceNum,
        Mock = l.IsMock,
        Status = l.Status,
        Created = l.CreatedAt,
        Completed = l.CompletedAt,
        Error = l.ErrorMessage
    });

    public IQueryable<LogRow> History(Filters f, long? invoiceId = null)
    {
        var q = Project(db.InvoicePostLogs.AsNoTracking());
        if (invoiceId.HasValue) q = q.Where(l => l.InvoiceId == invoiceId);
        if (f.Search?.Trim() is { Length: > 0 } search)
        {
            var numeric = long.TryParse(search, out var id);
            q = q.Where(l => l.Number.Contains(search) || (numeric && (l.InvoiceId == id || l.Id == id)));
        }
        if (f.Status != null) q = q.Where(l => l.Status == f.Status);
        if (f.Mock.HasValue) q = q.Where(l => l.Mock == f.Mock);
        if (f.From is { } start) q = q.Where(l => l.Created.Date >= start.ToDateTime(TimeOnly.MinValue));
        if (f.To is { } end) q = q.Where(l => l.Created.Date <= end.ToDateTime(TimeOnly.MinValue));
        var sorted = f.Sort switch
        {
            "log" => f.Asc ? q.OrderBy(l => l.Id) : q.OrderByDescending(l => l.Id),
            "completed" => f.Asc ? q.OrderBy(l => l.Completed) : q.OrderByDescending(l => l.Completed),
            "number" => f.Asc ? q.OrderBy(l => l.Number) : q.OrderByDescending(l => l.Number),
            "status" => f.Asc ? q.OrderBy(l => l.Status) : q.OrderByDescending(l => l.Status),
            _ => f.Asc ? q.OrderBy(l => l.Created) : q.OrderByDescending(l => l.Created)
        };
        return sorted.ThenByDescending(l => l.Id);
    }

    public async Task<InvoicePage> BrowseAsync(Filters f, int limit, CancellationToken ct)
    {
        var q = Invoices(f);
        var ids = q.Select(i => i.Id);
        var counts = await q.GroupBy(i => i.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(i => i.Key, i => i.Count, ct);
        var totals = await q.GroupBy(i => i.Currency).OrderBy(g => g.Key)
            .Select(g => new CurrencyTotal(g.Key, g.Sum(i => i.Amount))).ToListAsync(ct);
        var files = await db.ReportInvoiceAttachments.CountAsync(a => ids.Contains(a.InvoiceId), ct);
        var withFiles = await q.CountAsync(i => i.Attachments > 0, ct);

        var stats = new Metrics(files, withFiles, counts, totals);
        var currencies = await Rows.Select(i => i.Currency).Distinct().OrderBy(c => c).ToListAsync(ct);
        var page = new ReportPage(f, stats.Total, currencies);
        return new(page, await SliceAsync(q, page, ct), limit, stats);
    }

    public async Task<HistoryPage> LogsAsync(Filters f, long? id, CancellationToken ct)
    {
        var q = History(f, id);
        var page = new ReportPage(f, await q.CountAsync(ct),
            await db.InvoicePostLogs.Select(l => l.Status).Distinct().OrderBy(s => s).ToListAsync(ct), true, id);
        return new(page, await SliceAsync(q, page, ct));
    }

    private static Task<List<T>> SliceAsync<T>(IQueryable<T> q, ReportPage page, CancellationToken ct)
    {
        var f = page.Filter;
        f.Page = Math.Min(f.Page, page.Pages);
        return q.Skip((f.Page - 1) * f.Size).Take(f.Size).ToListAsync(ct);
    }

    public async Task<InvoiceDetail?> DetailAsync(long id, CancellationToken ct)
    {
        var row = await Rows.SingleOrDefaultAsync(i => i.Id == id, ct);
        if (row == null) return null;
        return new(row, await db.ReportInvoiceAttachments.AsNoTracking().Where(a => a.InvoiceId == id)
            .OrderBy(a => a.AttachedDocumentId).ToListAsync(ct));
    }

    public async Task<LogDetail?> LogAsync(long id, CancellationToken ct)
    {
        var q = db.InvoicePostLogs.AsNoTracking().Where(l => l.LogId == id);
        var row = await Project(q).SingleOrDefaultAsync(ct);
        if (row == null) return null;
        if (!row.Mock) return new(row, "Live payload withheld", "Live payload withheld");
        var data = await q.Select(l => new { l.RequestPayload, l.ResponsePayload }).SingleAsync(ct);
        return new(row, SafePayload(data.RequestPayload, false), SafePayload(data.ResponsePayload, true));
    }

    private static string SafePayload(string? json, bool response)
    {
        if (json == null) return "No payload recorded";
        if (json.Length > 16000) return "Payload withheld";
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var safe = new Dictionary<string, object>();
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Name == "invoiceId" && p.Value.TryGetInt64(out long id)) safe[p.Name] = id;
                if (response && p.Name == "success") safe[p.Name] = p.Value.GetBoolean();
                if (response && p.Name == "status" && p.Value.GetString() is string s && Posting.States.Contains(s))
                    safe[p.Name] = s;
                if (!response && p.Name == "invoiceAmount" && p.Value.TryGetDecimal(out decimal amount))
                    safe[p.Name] = amount;
                if (!response && p.Name == "invoiceDate" &&
                    DateOnly.TryParseExact(p.Value.GetString(), "yyyy-MM-dd", out var date)) safe[p.Name] = date;
                if (!response && p.Name == "invoiceCurrencyCode" && p.Value.GetString() is { Length: 3 } code &&
                    code.All(char.IsAsciiLetter)) safe[p.Name] = code;
            }
            return System.Text.Json.JsonSerializer.Serialize(safe, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        { return "Payload withheld"; }
    }
}
