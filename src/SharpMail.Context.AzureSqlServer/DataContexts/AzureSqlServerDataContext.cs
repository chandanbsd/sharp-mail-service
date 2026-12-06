using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using AttemptRecipient = SharpMail.Context.AzureSqlServer.Entities.AttemptRecipient;
using EmailSubmission = SharpMail.Context.AzureSqlServer.Entities.EmailSubmission;

namespace SharpMail.Context.AzureSqlServer.DataContexts;

internal sealed class AzureSqlServerDataContext(
    IDbContextFactory<EmailAuditContext> contexts) : IEmailAuditDataContext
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

    private static EmailSubmission Row(EmailAttempt attempt) => new()
    {
        AttemptId = attempt.AttemptId,
        Transport = attempt.Transport,
        ProviderMessageId = attempt.ProviderMessageId,
        Status = attempt.Status.ToString(),
        CorrelationId = attempt.CorrelationId,
        CreatedAtUtc = attempt.CreatedAtUtc,
        Payload = AuditJson.Write(attempt)
    };

    private async Task<bool> ReplaceAsync(EmailAttempt replacement, SubmissionStatus expected, CancellationToken token)
    {
        await using var db = await contexts.CreateDbContextAsync(token);
        var payload = AuditJson.Write(replacement);
        var status = replacement.Status.ToString();
        var from = expected.ToString();
        var updated = await db.Attempts.Where(a => a.AttemptId == replacement.AttemptId && a.Status == from)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Payload, payload)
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
