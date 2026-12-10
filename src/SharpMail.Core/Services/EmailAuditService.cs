using Microsoft.Extensions.Logging;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

internal sealed class EmailAuditService(
    IEmailAuditStore dataContext,
    TimeProvider clock,
    ILogger<EmailAuditService> logger) : IEmailAuditService
{
    public async Task<EmailAuditResult?> GetAsync(Guid id, CancellationToken token)
    {
        var attempt = await dataContext.FindAsync(id, token);
        if (attempt is null) return null;
        var events = await dataContext.ReadEventsAsync(id, token);
        if (events.FirstOrDefault(e => e.Notification.Kind == DeliveryKind.Delivered) is { } delivery)
            attempt = await SettleDeliveryAsync(attempt, delivery.Notification, token);
        var history = events.OrderBy(e => e.Notification.OccurredAtUtc).Select(e => e.ToResult()).ToArray();
        return new(attempt.ToResult(), history);
    }

    public async Task<DeliveryRecordResult> RecordAsync(Guid? attemptId, string? transport, string? providerMessageId,
        DeliveryNotificationInput notification, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentException.ThrowIfNullOrWhiteSpace(notification.EventId);
        ArgumentException.ThrowIfNullOrWhiteSpace(notification.RecipientAddress);
        if (!Enum.IsDefined(notification.Kind) || notification.OccurredAtUtc == default)
            throw new ArgumentException("Supply a delivery kind and occurrence time.");
        if (notification.Reason is { Length: > AuditLimits.MaxReasonLength })
            throw new ArgumentException($"A reason may not exceed {AuditLimits.MaxReasonLength} characters.");
        if (attemptId is null)
        {
            attemptId = await dataContext.ResolveProviderAttemptAsync(transport, providerMessageId, token);
            if (attemptId is null) return Unmatched(transport, providerMessageId, notification);
        }

        var attempt = await dataContext.FindAsync(attemptId.Value, token);
        if (attempt is null) return Unmatched(transport, providerMessageId, notification);
        attempt.EnsureSupported();
        var address = notification.RecipientAddress.Trim().ToLowerInvariant();
        if (!attempt.Message.RecipientAddresses().Contains(address))
            throw new ArgumentException("The address is not a recipient of this attempt.");

        var normalized = notification with { RecipientAddress = address, OccurredAtUtc = notification.OccurredAtUtc.ToUniversalTime() };
        var appended = await dataContext.TryAppendAsync(attemptId.Value, new(normalized, clock.GetUtcNow()), token);

        // A redelivered event can finish an interrupted resolution. Use the kind the store accepted.
        var evidence = normalized;
        if (!appended)
        {
            var key = DeliveryIdentity.Key(normalized);
            var events = await dataContext.ReadEventsAsync(attempt.AttemptId, token);
            evidence = events.FirstOrDefault(e => DeliveryIdentity.Key(e.Notification) == key)?.Notification;
            if (evidence is null) return Unmatched(transport, providerMessageId, notification);
        }
        if (evidence.Kind == DeliveryKind.Delivered) await SettleDeliveryAsync(attempt, evidence, token);

        return appended ? DeliveryRecordResult.Recorded : DeliveryRecordResult.Duplicate;
    }

    // SharpMail does not keep reports it cannot match. The host decides whether to replay them.
    private DeliveryRecordResult Unmatched(string? transport, string? providerMessageId, DeliveryNotificationInput notification)
    {
        logger.LogWarning("Unmatched {Kind} report {EventId} for transport {Transport}, provider message {ProviderMessageId}",
            notification.Kind, notification.EventId, transport, providerMessageId);
        return DeliveryRecordResult.Unmatched;
    }

    private async Task<EmailAttempt> SettleDeliveryAsync(EmailAttempt attempt, DeliveryNotificationInput delivery, CancellationToken token)
    {
        while (attempt.Status is SubmissionStatus.Pending or SubmissionStatus.Unknown)
        {
            attempt.EnsureSupported();
            var now = clock.GetUtcNow();
            var resolved = attempt with
            {
                Status = SubmissionStatus.Accepted,
                ResolvedAtUtc = now,
                CompletedAtUtc = attempt.CompletedAtUtc ?? now,
                ResolutionReason = $"Delivered event {delivery.EventId}",
                ResolvedFrom = attempt.Status,
                ResolvedBy = "provider"
            };
            if (await dataContext.TryResolveAsync(resolved, attempt.Status, token)) return resolved;
            var current = await dataContext.FindAsync(attempt.AttemptId, token);
            if (current is null || !current.SameGeneration(attempt)) break;
            attempt = current;
        }

        return attempt;
    }

    public Task<AttemptResolutionResult> ResolveAsync(Guid attemptId, SubmissionStatus status, string reason, CancellationToken token) =>
        ResolveAsync(attemptId, status, reason, "host", token);

    public async Task<AttemptResolutionResult> ResolveAsync(Guid attemptId, SubmissionStatus status, string reason, string actor, CancellationToken token)
    {
        if (status is not (SubmissionStatus.Accepted or SubmissionStatus.Failed))
            throw new ArgumentException("An attempt can only be resolved as Accepted or Failed.", nameof(status));
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Length > AuditLimits.MaxReasonLength)
            throw new ArgumentException($"A reason may not exceed {AuditLimits.MaxReasonLength} characters.", nameof(reason));

        var attempt = await dataContext.FindAsync(attemptId, token);
        if (attempt is null) return AttemptResolutionResult.NotFound;
        if (attempt.Status is not (SubmissionStatus.Pending or SubmissionStatus.Unknown)) return AttemptResolutionResult.NotResolvable;

        attempt.EnsureSupported();
        var now = clock.GetUtcNow();
        var resolved = attempt with
        {
            Status = status,
            ResolvedAtUtc = now,
            CompletedAtUtc = attempt.CompletedAtUtc ?? now,
            ResolvedBy = actor,
            ResolvedFrom = attempt.Status,
            ResolutionReason = reason
        };
        if (!await dataContext.TryResolveAsync(resolved, attempt.Status, token)) return AttemptResolutionResult.NotResolvable;
        logger.LogInformation("Attempt {AttemptId} resolved from {PreviousStatus} to {Status} by {Actor}",
            attemptId, attempt.Status, status, actor);
        return AttemptResolutionResult.Resolved;
    }

    public async Task<IReadOnlyList<AttemptSummary>> SearchAsync(AttemptQuery query, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await dataContext.SearchSummariesAsync(query.Normalize(), token);
    }

    public Task<bool> DeleteAsync(Guid attemptId, CancellationToken token) => DeleteAsync(attemptId, "host", token);

    public async Task<bool> DeleteAsync(Guid attemptId, string actor, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        // Logged before and after, so an interrupted delete still shows who asked for it.
        logger.LogInformation("Deletion of attempt {AttemptId} requested by {Actor}", attemptId, actor);
        var deleted = await dataContext.DeleteAsync(attemptId, token);
        logger.LogInformation("Deletion of attempt {AttemptId} by {Actor} finished, removed: {Deleted}", attemptId, actor, deleted);
        return deleted;
    }

    public Task<int> PurgeAsync(DateTimeOffset olderThan, CancellationToken token) => PurgeAsync(olderThan, "host", token);

    public async Task<int> PurgeAsync(DateTimeOffset olderThan, string actor, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        if (olderThan == default || olderThan > clock.GetUtcNow())
            throw new ArgumentException("Give a time in the past; records created before it are deleted.", nameof(olderThan));
        var cutoff = olderThan.ToUniversalTime();
        logger.LogInformation("Purge of attempts created before {Cutoff:O} requested by {Actor}", cutoff, actor);
        var removed = await dataContext.PurgeAsync(cutoff, token);
        logger.LogInformation("Purge of attempts created before {Cutoff:O} by {Actor} removed {Count}", cutoff, actor, removed);
        return removed;
    }
}
