
namespace APInvoice.Dashboard.Models
{
    public class ReportInvoiceAttachment
    {
        public long AttachedDocumentId { get; set; }

        public long InvoiceId { get; set; }

        public long? DocumentId { get; set; }

        public string? EntityName { get; set; }

        public DateTimeOffset? AttachmentDate { get; set; }

        public string? AttachmentCreatedBy { get; set; }

        public ReportInvoice Invoice { get; set; } = null!;
    }
}
