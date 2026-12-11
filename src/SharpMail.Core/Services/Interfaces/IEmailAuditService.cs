using SharpMail.Data.Models;

namespace SharpMail.Core.Services.Interfaces;

public interface IEmailAuditService
{
    Task<EmailAuditResult?> GetAsync(Guid id, CancellationToken token);

    /// <summary>
    /// Records a provider report about one recipient. Identify the attempt by its ID, or by transport and provider
    /// message ID. A Delivered report also resolves a Pending or Unknown attempt as Accepted.
    /// </summary>
    Task<DeliveryRecordResult> RecordAsync(
        Guid? attemptId,
        string? transport,
        string? providerMessageId,
        DeliveryNotificationInput notification,
        CancellationToken token);

    /// <summary>
    /// Settles a Pending or Unknown attempt as Accepted or Failed on the host's authority, recording the reason.
    /// SharpMail never resends. A finished attempt cannot be resolved again.
    /// </summary>
    Task<AttemptResolutionResult> ResolveAsync(Guid attemptId, SubmissionStatus status, string reason, CancellationToken token);

    /// <summary>Settles an attempt and records the authenticated operator or system identity.</summary>
    Task<AttemptResolutionResult> ResolveAsync(Guid attemptId, SubmissionStatus status, string reason, string actor, CancellationToken token);

    /// <summary>Finds attempts by correlation ID, recipient, status or creation date, newest first.</summary>
    Task<IReadOnlyList<AttemptSummary>> SearchAsync(AttemptQuery query, CancellationToken token);

    /// <summary>Deletes one attempt with its events and attachments. Returns false when it does not exist.</summary>
    Task<bool> DeleteAsync(Guid attemptId, CancellationToken token);

    /// <summary>Deletes one attempt and logs the authenticated operator or system identity that asked.</summary>
    Task<bool> DeleteAsync(Guid attemptId, string actor, CancellationToken token);

    /// <summary>
    /// Deletes every attempt created before the given time, with its events and attachments, and returns how many.
    /// The time may not be in the future, so a purge cannot erase current records by mistake.
    /// </summary>
    Task<int> PurgeAsync(DateTimeOffset olderThan, CancellationToken token);

    /// <summary>Purges and logs the authenticated operator or system identity that asked.</summary>
    Task<int> PurgeAsync(DateTimeOffset olderThan, string actor, CancellationToken token);
}
