using System.ComponentModel.DataAnnotations;
using APInvoice.Dashboard.Models;
using APInvoice.Dashboard.Services;

namespace APInvoice.Dashboard.ViewModels;

public class Filters : IValidatableObject
{
    [StringLength(100)] public string? Search { get; set; }
    [StringLength(3)] public string? Currency { get; set; }
    [StringLength(30)] public string? Status { get; set; }
    public bool? Attached { get; set; }
    public bool? Mock { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    [RegularExpression("date|number|amount|status|log|completed")] public string Sort { get; set; } = "date";
    public bool Asc { get; set; }
    [Range(1, 20000000)] public int Page { get; set; } = 1;
    public int Size { get; set; } = 10;
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (From > To) yield return new("Start date must precede or match end date.");
        if (Size is not (10 or 25 or 50 or 100)) yield return new("Choose a listed page size.");
    }
}

public class InvoiceRow
{
    public long Id { get; init; }
    public required string Number { get; init; }
    public DateTimeOffset Date { get; init; }
    public decimal Amount { get; init; }
    public required string Currency { get; init; }
    public int Attachments { get; init; }
    public required string Status { get; init; }
    public bool Eligible => Status is Posting.Pending or Posting.Failed;
}
public class LogRow
{
    public long Id { get; init; }
    public long InvoiceId { get; init; }
    public required string Number { get; init; }
    public required string Status { get; init; }
    public bool Mock { get; init; }
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset? Completed { get; init; }
    public string? Error { get; init => field = Posting.SafeError(value); }
    public string Duration => Completed is { } end ? $"{(end - Created).TotalSeconds:N3} s" : "—";
}
public record CurrencyTotal(string Currency, decimal Amount);
public record Metrics(int Files, int WithFiles, Dictionary<string, int> Counts, List<CurrencyTotal> Totals)
{
    public int Total => Counts.Values.Sum();
}
public record ReportPage(Filters Filter, int Count, List<string> Options, bool History = false, long? InvoiceId = null)
{
    public int Pages => Math.Max(1, (int)Math.Ceiling((double)Count / Filter.Size));
}
public record InvoicePage(ReportPage Page, List<InvoiceRow> Rows, int Limit, Metrics Stats);
public record HistoryPage(ReportPage Page, List<LogRow> Rows);
public record InvoiceDetail(InvoiceRow Row, List<ReportInvoiceAttachment> Attachments);
public record LogDetail(LogRow Row, string Request, string Response);
