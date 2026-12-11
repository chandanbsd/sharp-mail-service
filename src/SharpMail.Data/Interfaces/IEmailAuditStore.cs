using SharpMail.Data.Entities;
using SharpMail.Data.Models;

namespace SharpMail.Data.Interfaces;

/// <summary>The storage an audit provider implements. Every provider must behave identically.</summary>
public interface IEmailAuditStore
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

    /// <summary>Returns the IDs of matching attempts, newest first, up to the query's limit. The query is already normalized.</summary>
    Task<IReadOnlyList<Guid>> SearchAsync(AttemptQuery query, CancellationToken cancellationToken);

    /// <summary>Returns summary projections. Providers can avoid downloading full messages.</summary>
    async Task<IReadOnlyList<AttemptSummary>> SearchSummariesAsync(AttemptQuery query, CancellationToken token)
    {
        var summaries = new List<AttemptSummary>();
        foreach (var id in await SearchAsync(query, token))
            if (await FindAsync(id, token) is { } attempt) summaries.Add(AttemptSummary.From(attempt));
        return summaries;
    }

    /// <summary>Removes an attempt with its events, attachments and provider index. Returns false when it does not exist.</summary>
    Task<bool> DeleteAsync(Guid attemptId, CancellationToken cancellationToken);

    /// <summary>Removes every attempt created before the cutoff, with everything stored for it. Returns how many were removed.</summary>
    Task<int> PurgeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken);
}
