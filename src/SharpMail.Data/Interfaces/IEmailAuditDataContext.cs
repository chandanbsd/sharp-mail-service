using SharpMail.Data.Entities;
using SharpMail.Data.Models;

namespace SharpMail.Data.Interfaces;

/// <summary>The storage an audit provider implements. Every provider must behave identically.</summary>
public interface IEmailAuditDataContext
{
    /// <summary>Stores a new attempt. Returns false when the attempt ID already exists.</summary>
    Task<bool> TryCreateAsync(EmailAttempt attempt, CancellationToken cancellationToken);

    Task<EmailAttempt?> FindAsync(Guid attemptId, CancellationToken cancellationToken);

    /// <summary>Records the sender's outcome. Returns false, changing nothing, unless the attempt is still Pending.</summary>
    Task<bool> CompleteAsync(EmailAttempt completed, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces an attempt whose status is still <paramref name="expected"/> with <paramref name="resolved"/>.
    /// Returns false, changing nothing, when the attempt is missing or has another status.
    /// </summary>
    Task<bool> TryResolveAsync(EmailAttempt resolved, SubmissionStatus expected, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> FindByProviderIdAsync(string transport, string messageId, CancellationToken cancellationToken);

    Task<bool> TryAppendAsync(Guid attemptId, RecipientDeliveryEvent delivery, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecipientDeliveryEvent>> ReadEventsAsync(Guid attemptId, CancellationToken cancellationToken);
}
