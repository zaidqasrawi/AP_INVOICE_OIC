
namespace APInvoice.Dashboard.Models
{
    public class ReportInvoice
    {
        public long InvoiceId { get; set; }

        public string InvoiceNum { get; set; } = "";

        public DateTimeOffset InvoiceDate { get; set; }

        public decimal InvoiceAmount { get; set; }

        public string InvoiceCurrencyCode { get; set; } = "";

        public List<ReportInvoiceAttachment> Attachments
            { get; set; } = new();
        public List<InvoicePostLog> PostLogs { get; set; }
        = new();
    }
}
