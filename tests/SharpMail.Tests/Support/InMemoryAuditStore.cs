using System.Collections.Concurrent;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;

namespace SharpMail.Tests.Support;

internal sealed class InMemoryAuditStore : IEmailAuditDataContext
{
    private readonly ConcurrentDictionary<Guid, EmailAttempt> attempts = new();
    private readonly ConcurrentDictionary<(Guid Attempt, string Key), RecipientDeliveryEvent> events = new();

    public bool FailCompletion { get; set; }

    public bool FailCreation { get; set; }

    public Task<bool> TryCreateAsync(EmailAttempt attempt, CancellationToken cancellationToken)
    {
        if (FailCreation) throw new InvalidOperationException("Store unavailable.");
        return Task.FromResult(attempts.TryAdd(attempt.AttemptId, attempt));
    }

    public Task<EmailAttempt?> FindAsync(Guid attemptId, CancellationToken cancellationToken) =>
        Task.FromResult(attempts.GetValueOrDefault(attemptId));

    public Task CompleteAsync(EmailAttempt completed, CancellationToken cancellationToken)
    {
        if (FailCompletion) throw new InvalidOperationException("Store unavailable.");
        attempts[completed.AttemptId] = completed;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Guid>> FindByProviderIdAsync(string transport, string messageId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(attempts.Values
            .Where(a => a.Transport == transport && a.ProviderMessageId == messageId).Select(a => a.AttemptId).Take(2).ToArray());

    public Task<bool> TryAppendAsync(Guid attemptId, RecipientDeliveryEvent delivery, CancellationToken cancellationToken) =>
        Task.FromResult(events.TryAdd((attemptId, SharpMail.Data.DeliveryIdentity.Key(delivery.Notification)), delivery));

    public Task<IReadOnlyList<RecipientDeliveryEvent>> ReadEventsAsync(Guid attemptId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RecipientDeliveryEvent>>(events.Where(e => e.Key.Attempt == attemptId).Select(e => e.Value).ToArray());
}
