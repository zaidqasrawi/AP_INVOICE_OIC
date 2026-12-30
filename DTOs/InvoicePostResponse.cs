
namespace APInvoice.Dashboard.DTOs
{
    public class InvoicePostResponse
    {
        public bool Success { get; set; }

        public long InvoiceId { get; set; }

        public string Status { get; set; } = "";

        public string Message { get; set; } = "";
    }
}
