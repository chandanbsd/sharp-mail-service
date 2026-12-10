using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using AttemptRecipient = SharpMail.Store.AzureSqlServer.Entities.AttemptRecipient;
using EmailSubmission = SharpMail.Store.AzureSqlServer.Entities.EmailSubmission;

namespace SharpMail.Store.AzureSqlServer.Stores;

internal sealed class SqlServerAuditStore(
    IDbContextFactory<EmailAuditContext> contexts) : IEmailAuditStore
{
    public async Task<bool> TryCreateAsync(EmailAttempt attempt, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        db.Attempts.Add(Row(attempt));
        db.Recipients.AddRange(attempt.Message.RecipientAddresses()
            .Select(address => new AttemptRecipient { AttemptId = attempt.AttemptId, Address = address }));
        return await InsertAsync(db, token);
    }

    public async Task<EmailAttempt?> FindAsync(Guid attemptId, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        var payload = await db.Attempts.Where(a => a.AttemptId == attemptId).Select(a => a.Payload).SingleOrDefaultAsync(token);
        return payload is null ? null : AuditJson.Read<EmailAttempt>(payload);
    }

    public Task<bool> CompleteAsync(EmailAttempt completed, CancellationToken token) =>
        ReplaceAsync(completed, SubmissionStatus.Pending, token);

    public Task<bool> TryResolveAsync(EmailAttempt resolved, SubmissionStatus expected, CancellationToken token) =>
        ReplaceAsync(resolved, expected, token);

    public async Task<IReadOnlyList<Guid>> FindByProviderIdAsync(string transport, string messageId, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        return await db.Attempts.Where(a => a.Transport == transport && a.ProviderMessageId == messageId)
            .Select(a => a.AttemptId).Take(2).ToListAsync(token);
    }

    public async Task<bool> TryAppendAsync(Guid attemptId, RecipientDeliveryEvent delivery, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        db.Deliveries.Add(new() { AttemptId = attemptId, EventKey = DeliveryIdentity.Key(delivery.Notification), Payload = AuditJson.Write(delivery) });
        return await InsertAsync(db, token);
    }

    public async Task<IReadOnlyList<RecipientDeliveryEvent>> ReadEventsAsync(Guid attemptId, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        var rows = await db.Deliveries.Where(e => e.AttemptId == attemptId).Select(e => e.Payload).ToListAsync(token);
        return rows.Select(AuditJson.Read<RecipientDeliveryEvent>).ToArray();
    }

    public async Task<IReadOnlyList<Guid>> SearchAsync(AttemptQuery query, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        return await Matching(db, query).Select(a => a.AttemptId).ToListAsync(token);
    }

    public async Task<IReadOnlyList<AttemptSummary>> SearchSummariesAsync(AttemptQuery query, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        // Rows written before the Summary column fall back to their payload, one at a time.
        var rows = Matching(db, query).Select(a => new { a.Summary, Payload = a.Summary == null ? a.Payload : null });
        var summaries = new List<AttemptSummary>();
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(token))
        {
            summaries.Add(row.Summary is { } summary
                ? AuditJson.Read<AttemptSummary>(summary)
                : AttemptSummary.From(AuditJson.Read<EmailAttempt>(row.Payload!)));
        }

        return summaries;
    }

    private static IQueryable<EmailSubmission> Matching(EmailAuditContext db, AttemptQuery query)
    {
        var found = db.Attempts.AsQueryable();
        if (query.CorrelationId is { } correlation) found = found.Where(a => a.CorrelationId == correlation);
        if (query.Status is { } status)
        {
            var name = status.ToString();
            found = found.Where(a => a.Status == name);
        }

        if (query.CreatedFrom is { } from) found = found.Where(a => a.CreatedAtUtc >= from);
        if (query.CreatedBefore is { } before) found = found.Where(a => a.CreatedAtUtc < before);
        if (query.RecipientAddress is { } address)
            found = found.Where(a => db.Recipients.Any(r => r.AttemptId == a.AttemptId && r.Address == address));
        if (query.After is { } after)
        {
            var time = after.CreatedAtUtc;
            var id = after.AttemptId;
            found = found.Where(a => a.CreatedAtUtc < time || (a.CreatedAtUtc == time && a.AttemptId.CompareTo(id) > 0));
        }

        return found.OrderByDescending(a => a.CreatedAtUtc).ThenBy(a => a.AttemptId).Take(query.Limit);
    }

    // Recipients and deliveries go with the attempt through their cascading foreign keys.
    public async Task<bool> DeleteAsync(Guid attemptId, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        return await db.Attempts.Where(a => a.AttemptId == attemptId).ExecuteDeleteAsync(token) == 1;
    }

    public async Task<int> PurgeAsync(DateTimeOffset createdBefore, CancellationToken token)
    {
        // Deleting in batches keeps each statement and its locks small.
        var total = 0;
        while (true)
        {
            await using var db = await contexts.CreateDbContextAsync(token);
            var batch = await db.Attempts.Where(a => a.CreatedAtUtc < createdBefore).Select(a => a.AttemptId).Take(500).ToListAsync(token);
            if (batch.Count == 0) return total;
            total += await db.Attempts.Where(a => batch.Contains(a.AttemptId) && a.CreatedAtUtc < createdBefore).ExecuteDeleteAsync(token);
        }
    }

    private static EmailSubmission Row(EmailAttempt attempt) => new()
    {
        AttemptId = attempt.AttemptId,
        Transport = attempt.Transport,
        ProviderMessageId = attempt.ProviderMessageId,
        Status = attempt.Status.ToString(),
        CorrelationId = attempt.CorrelationId,
        CreatedAtUtc = attempt.CreatedAtUtc,
        Summary = AuditJson.Write(AttemptSummary.From(attempt)),
        Payload = AuditJson.Write(attempt)
    };

    private async Task<bool> ReplaceAsync(EmailAttempt replacement, SubmissionStatus expected, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        var payload = AuditJson.Write(replacement);
        var summary = AuditJson.Write(AttemptSummary.From(replacement));
        var status = replacement.Status.ToString();
        var from = expected.ToString();
        var updated = await db.Attempts.Where(a => a.AttemptId == replacement.AttemptId && a.Status == from && a.CreatedAtUtc == replacement.CreatedAtUtc)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Payload, payload)
                .SetProperty(a => a.Summary, summary)
                .SetProperty(a => a.Status, status)
                .SetProperty(a => a.ProviderMessageId, replacement.ProviderMessageId), token);
        return updated == 1;
    }

    private static async Task<bool> InsertAsync(EmailAuditContext db, CancellationToken token)
    {
        try
        {
            await db.SaveChangesAsync(token);
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return false;
        }
    }
}
