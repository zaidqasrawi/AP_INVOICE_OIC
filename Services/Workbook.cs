using System.Globalization;
using APInvoice.Dashboard.ViewModels;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace APInvoice.Dashboard.Services;

public static class Workbook
{
    public const string Mime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static Task<byte[]> Invoices(IAsyncEnumerable<InvoiceRow> rows, CancellationToken ct) =>
        Write("Invoices", ["Invoice ID", "Invoice number", "Date", "Amount", "Currency", "Attachments", "Mock status"],
            rows, r => [r.Id.ToString(), r.Number, r.Date.ToString("yyyy-MM-dd"),
                r.Amount.ToString("F4",CultureInfo.InvariantCulture), r.Currency, r.Attachments.ToString(),r.Status], ct);

    public static Task<byte[]> History(IAsyncEnumerable<LogRow> rows, CancellationToken ct) =>
        Write("History", ["Log ID", "Invoice ID", "Invoice number", "Status", "Mode", "Created", "Completed", "Duration", "Error"],
            rows, r => [r.Id.ToString(),r.InvoiceId.ToString(),r.Number,r.Status,r.Mock ? "Mock" : "Live",
                r.Created.ToString("O"),r.Completed?.ToString("O") ?? "",r.Duration,r.Error ?? ""], ct);

    private static async Task<byte[]> Write<T>(string name, string[] headers, IAsyncEnumerable<T> rows,
        Func<T, string[]> fields, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(buffer, SpreadsheetDocumentType.Workbook))
        {
            var book = doc.AddWorkbookPart();
            var sheets = new Sheets();
            book.Workbook = new DocumentFormat.OpenXml.Spreadsheet.Workbook(sheets);
            OpenXmlWriter? writer = null;
            int count = 0;
            void Start()
            {
                var part = book.AddNewPart<WorksheetPart>();
                uint number = (uint)sheets.ChildElements.Count + 1;
                sheets.Append(new Sheet { Name = $"{name} {number}", SheetId = number, Id = book.GetIdOfPart(part) });
                writer = OpenXmlWriter.Create(part);
                writer.WriteStartElement(new Worksheet());
                writer.WriteElement(new Columns(new Column { Min = 1, Max = (uint)headers.Length, Width = 28, CustomWidth = true }));
                writer.WriteStartElement(new SheetData());
                Add(headers);
                count = 0;
            }
            void Add(string[] values)
            {
                writer!.WriteStartElement(new Row());
                // Literal strings avoid both Excel's 15-digit rounding and formula interpretation.
                foreach (string value in values)
                    writer.WriteElement(new Cell(new InlineString(new Text(string.Concat(value.Where(System.Xml.XmlConvert.IsXmlChar)))
                    { Space = SpaceProcessingModeValues.Preserve }))
                    { DataType = CellValues.InlineString });
                writer.WriteEndElement();
            }
            void Finish()
            {
                writer!.WriteEndElement();
                writer.WriteEndElement();
                writer.Dispose();
            }
            Start();
            try
            {
                await foreach (var item in rows.WithCancellation(ct))
                {
                    if (count == 1048575) { Finish(); Start(); }
                    Add(fields(item));
                    count++;
                }
            }
            finally { Finish(); }
        }
        return buffer.ToArray();
    }
}
