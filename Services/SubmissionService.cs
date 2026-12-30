using System.Text.Json;
using APInvoice.Dashboard.Data;
using APInvoice.Dashboard.DTOs;
using APInvoice.Dashboard.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace APInvoice.Dashboard.Services;

public static class Posting
{
    public const string Pending = "Pending", Processing = "Processing", Received = "MockReceived", Failed = "MockFailed";
    public const string SimulatedError = "Configured mock failure.", Interrupted = "Mock interrupted or expired.",
        Invalid = "Unexpected mock response.", Error = "Mock attempt failed.";
    public static readonly string[] States = [Pending, Processing, Received, Failed];
    public static string Label(string s) => s switch { Received => "Mock received", Failed => "Mock failed", _ => s };
    public static string? SafeError(string? text) => text switch
    {
        null or "" => null,
        SimulatedError or Interrupted or Invalid or Error => text,
        _ => "Error details withheld"
    };
}

public record BatchResult(int Received, int Failed, int Skipped)
{
    public override string ToString() => $"Mock run · {Received} received, {Failed} failed, {Skipped} skipped.";
}

public class SubmissionService(ApplicationDbContext db, IMockGateway gateway, IOptions<MockSettings> settings,
    ILogger<SubmissionService> logger)
{
    public int Limit => settings.Value.BatchSize;

    public async Task<BatchResult> SubmitAsync(IEnumerable<long> input, CancellationToken token)
    {
        long[] ids = input.Distinct().Take(Limit + 1).ToArray();
        if (ids.Length == 0 || ids.Length > Limit || ids.Any(id => id <= 0))
            throw new ArgumentException($"Choose 1 to {Limit} valid invoice IDs.", nameof(input));

        var eligible = await db.ReportInvoices.AsNoTracking().Where(i => ids.Contains(i.InvoiceId)
            && !i.PostLogs.Any(l => l.IsMock && (l.BlocksRetry || l.Status == Posting.Received || l.Status == Posting.Processing)))
            .ToListAsync(token);
        int received = 0, failed = 0, skipped = ids.Length - eligible.Count;
        foreach (var invoice in eligible)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (await AttemptAsync(invoice, token)) received++;
                else failed++;
            }
            catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
            {
                skipped++;
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                logger.LogWarning("Mock log write failed ({Kind}) for {Id}", ex.GetType().Name, invoice.InvoiceId);
                failed++;
            }
            finally { db.ChangeTracker.Clear(); }
        }
        return new(received, failed, skipped);
    }

    private async Task<bool> AttemptAsync(ReportInvoice invoice, CancellationToken token)
    {
        var request = new InvoicePostRequest
        {
            InvoiceId = invoice.InvoiceId,
            InvoiceNum = invoice.InvoiceNum,
            InvoiceDate = invoice.InvoiceDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            InvoiceAmount = invoice.InvoiceAmount,
            InvoiceCurrencyCode = invoice.InvoiceCurrencyCode
        };
        var log = new InvoicePostLog
        {
            InvoiceId = invoice.InvoiceId,
            IsMock = true,
            BlocksRetry = true,
            Status = Posting.Processing,
            CreatedAt = DateTimeOffset.UtcNow,
            RequestPayload = JsonSerializer.Serialize(request, JsonSerializerOptions.Web)
        };
        db.InvoicePostLogs.Add(log);
        await db.SaveChangesAsync(token); // SQL filtered unique index owns the claim.
        InvoicePostResponse? response = null;
        string? error = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.Value.TimeoutSeconds));
        try
        {
            response = await gateway.PostInvoiceAsync(request, deadline.Token).WaitAsync(deadline.Token);
            if (response is null || response.InvoiceId != invoice.InvoiceId ||
                !response.Success || response.Status != Posting.Received)
                error = response is { Success: false, Status: Posting.Failed } && response.InvoiceId == invoice.InvoiceId
                    ? Posting.SimulatedError : Posting.Invalid;
        }
        catch (OperationCanceledException) { error = Posting.Interrupted; }
        catch (Exception) { error = Posting.Error; }

        // Finish the claimed mock even when the browser disconnects. Never overwrite a recovered claim.
        bool success = error is null;
        string? payload = response == null ? null : JsonSerializer.Serialize(response, JsonSerializerOptions.Web);
        var changed = await db.InvoicePostLogs
            .Where(l => l.LogId == log.LogId && l.IsMock && l.BlocksRetry && l.Status == Posting.Processing)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Status, success ? Posting.Received : Posting.Failed)
                .SetProperty(l => l.BlocksRetry, success).SetProperty(l => l.ErrorMessage, error)
                .SetProperty(l => l.ResponsePayload, payload).SetProperty(l => l.CompletedAt, DateTimeOffset.UtcNow),
                CancellationToken.None);
        token.ThrowIfCancellationRequested();
        return success && changed == 1;
    }

    public Task<int> RecoverAsync(CancellationToken token)
    {
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-settings.Value.StaleMinutes);
        return db.InvoicePostLogs.Where(l => l.IsMock && l.BlocksRetry && l.Status == Posting.Processing &&
                l.CompletedAt == null && l.CreatedAt < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.BlocksRetry, false)
                .SetProperty(l => l.Status, Posting.Failed).SetProperty(l => l.ErrorMessage, Posting.Interrupted)
                .SetProperty(l => l.CompletedAt, DateTimeOffset.UtcNow), token);
    }
}

public class RecoveryWorker(IServiceScopeFactory scopes, ILogger<RecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<SubmissionService>().RecoverAsync(stoppingToken);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Mock recovery unavailable. Check SQL connectivity and schema.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
