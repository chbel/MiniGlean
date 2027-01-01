using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Common;
using MiniGlean.Api.Data;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Documents;

/// <summary>Wakes the worker. The queue itself is the Status column, so nothing is lost on a restart.</summary>
public class DocumentQueue
{
    private readonly Channel<bool> _signal = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    public void Wake() => _signal.Writer.TryWrite(true);
    public ValueTask<bool> WaitAsync(CancellationToken ct) => _signal.Reader.ReadAsync(ct);
}

public class DocumentWorker(IServiceScopeFactory scopes, DocumentQueue queue, ILogger<DocumentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await using (var scope = scopes.CreateAsyncScope())
            {
                // Anything still "Processing" was interrupted by a restart.
                await scope.ServiceProvider.GetRequiredService<AppDbContext>().Documents.IgnoreQueryFilters()
                    .Where(d => d.Status == DocumentStatus.Processing)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DocumentStatus.Queued), ct);
            }
            queue.Wake();
            while (true)
            {
                await queue.WaitAsync(ct);
                try
                {
                    while (await ProcessNextAsync(ct)) { }
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    logger.LogError(e, "Document queue failed; retrying shortly");
                    await Task.Delay(TimeSpan.FromSeconds(10), ct);
                    queue.Wake();
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var next = await db.Documents.IgnoreQueryFilters().Where(d => d.Status == DocumentStatus.Queued)
            .OrderBy(d => d.CreatedAt).Select(d => new { d.Id, d.WorkspaceId }).FirstOrDefaultAsync(ct);
        if (next is null) return false;

        // From here on, this scope can only touch the document's own workspace.
        scope.ServiceProvider.GetRequiredService<CurrentUser>().Set(Guid.Empty, next.WorkspaceId, WorkspaceRole.Member);
        await SetStatusAsync(db, next.Id, DocumentStatus.Processing, null, ct);
        try
        {
            await scope.ServiceProvider.GetRequiredService<DocumentProcessor>().ProcessAsync(next.Id, ct);
        }
        catch (ApiException e)
        {
            await SetStatusAsync(db, next.Id, DocumentStatus.Failed, e.Message, ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogError(e, "Processing document {Id} failed", next.Id);
            await SetStatusAsync(db, next.Id, DocumentStatus.Failed, "Something went wrong while reading this document. Try again.", ct);
        }
        return true;
    }

    private static Task SetStatusAsync(AppDbContext db, Guid id, DocumentStatus status, string? error, CancellationToken ct) =>
        db.Documents.Where(d => d.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, status).SetProperty(d => d.Error, error), ct);
}
