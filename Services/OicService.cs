using APInvoice.Dashboard.DTOs;

namespace APInvoice.Dashboard.Services;

public sealed class MockSettings
{
    public bool MockMode { get; init; } = true;
    public string? Endpoint { get; init; }
    public int BatchSize { get; init; } = 50;
    public int TimeoutSeconds { get; init; } = 30;
    public int StaleMinutes { get; init; } = 10;
    public long[] FailInvoiceIds { get; init; } = [];
}

public interface IMockGateway
{
    Task<InvoicePostResponse> PostInvoiceAsync(InvoicePostRequest invoice, CancellationToken token);
}

public sealed class OicService(HttpClient client, Microsoft.Extensions.Options.IOptions<MockSettings> settings) : IMockGateway
{
    public Task<InvoicePostResponse> PostInvoiceAsync(InvoicePostRequest invoice, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!settings.Value.MockMode || client.BaseAddress != null || !string.IsNullOrWhiteSpace(settings.Value.Endpoint))
            throw new InvalidOperationException("Only local simulation is supported.");
        bool fail = settings.Value.FailInvoiceIds.Contains(invoice.InvoiceId);
        return Task.FromResult(new InvoicePostResponse
        {
            InvoiceId = invoice.InvoiceId,
            Success = !fail,
            Status = fail ? Posting.Failed : Posting.Received,
            Message = fail ? Posting.SimulatedError : "Mock received. No invoice was sent."
        });
    }
}
