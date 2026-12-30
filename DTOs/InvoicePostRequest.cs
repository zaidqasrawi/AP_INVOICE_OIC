
namespace APInvoice.Dashboard.DTOs
{
    public class InvoicePostRequest
    {
        public long InvoiceId { get; set; }

        public string InvoiceNum { get; set; } = "";

        public string InvoiceDate { get; set; } = "";

        public decimal InvoiceAmount { get; set; }

        public string InvoiceCurrencyCode { get; set; } = "";
    }
}
