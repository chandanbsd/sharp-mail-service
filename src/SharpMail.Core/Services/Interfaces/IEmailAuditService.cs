using SharpMail.Data.Models;

namespace SharpMail.Core.Services.Interfaces;

public interface IEmailAuditService
{
    Task<EmailAuditResult?> GetAsync(Guid id, CancellationToken token);

    Task<bool?> RecordAsync(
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
}
