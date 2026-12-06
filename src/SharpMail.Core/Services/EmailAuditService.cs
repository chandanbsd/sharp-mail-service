using SharpMail.Core.Services.Interfaces;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

internal sealed class EmailAuditService(
    IEmailAuditDataContext dataContext,
    TimeProvider clock) : IEmailAuditService
{
    public async Task<EmailAuditResult?> GetAsync(Guid id, CancellationToken token)
    {
        var attempt = await dataContext.FindAsync(id, token);
        if (attempt is null) return null;
        var events = await dataContext.ReadEventsAsync(id, token);
        var history = events.OrderBy(e => e.Notification.OccurredAtUtc).Select(e => e.ToResult()).ToArray();
        return new(attempt.ToResult(), history);
    }

    public async Task<bool?> RecordAsync(Guid? attemptId, string? transport, string? providerMessageId,
        DeliveryNotificationInput notification, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentException.ThrowIfNullOrWhiteSpace(notification.EventId);
        if (!Enum.IsDefined(notification.Kind) || notification.OccurredAtUtc == default)
            throw new ArgumentException("Supply a delivery kind and occurrence time.");
        if (attemptId is null)
        {
            attemptId = await dataContext.ResolveProviderAttemptAsync(transport, providerMessageId, token);
            if (attemptId is null) return null;
        }
        var attempt = await dataContext.FindAsync(attemptId.Value, token);
        if (attempt is null) return null;
        var recipients = notification.RecipientRole switch
        {
            "To" => attempt.Message.To,
            "Cc" => attempt.Message.Cc,
            "Bcc" => attempt.Message.Bcc,
            _ => throw new ArgumentException("Unknown recipient role.")
        };
        if ((uint)notification.RecipientIndex >= recipients.Length)
            throw new ArgumentException("Recipient index is outside the stored list.");
        var normalized = notification with { OccurredAtUtc = notification.OccurredAtUtc.ToUniversalTime() };
        return await dataContext.TryAppendAsync(attemptId.Value, new(normalized, clock.GetUtcNow()), token);
    }

    public async Task<AttemptResolutionResult> ResolveAsync(Guid attemptId, SubmissionStatus status, string reason, CancellationToken token)
    {
        if (status is not (SubmissionStatus.Accepted or SubmissionStatus.Failed))
            throw new ArgumentException("An attempt can only be resolved as Accepted or Failed.", nameof(status));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Length > AuditLimits.MaxReasonLength)
            throw new ArgumentException($"A reason may not exceed {AuditLimits.MaxReasonLength} characters.", nameof(reason));

        var attempt = await dataContext.FindAsync(attemptId, token);
        if (attempt is null) return AttemptResolutionResult.NotFound;
        if (attempt.Status is not (SubmissionStatus.Pending or SubmissionStatus.Unknown)) return AttemptResolutionResult.NotResolvable;

        var resolved = attempt with { Status = status } with { ResolvedAtUtc = clock.GetUtcNow(), ResolutionReason = reason };
        return await dataContext.TryResolveAsync(resolved, attempt.Status, token)
            ? AttemptResolutionResult.Resolved
            : AttemptResolutionResult.NotResolvable;
    }
}
