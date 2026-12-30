
namespace APInvoice.Dashboard.Models
{
    public class InvoicePostLog
    {
        public long LogId { get; set; }

        public long InvoiceId { get; set; }

        public string RequestPayload { get; set; } = "";

        public string? ResponsePayload { get; set; }

        public string Status { get; set; } = Services.Posting.Processing;

        public string? ErrorMessage { get; set; }

        public bool IsMock { get; set; }

        public bool BlocksRetry { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset? CompletedAt { get; set; }

        public ReportInvoice Invoice { get; set; } = null!;
    }
}
