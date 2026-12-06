using System.Collections.Concurrent;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Tests.Support;

internal sealed class InMemoryAuditStore : IEmailAuditDataContext
{
    private readonly ConcurrentDictionary<Guid, EmailAttempt> attempts = new();
    private readonly ConcurrentDictionary<(Guid Attempt, string Key), RecipientDeliveryEvent> events = new();

    public IReadOnlyCollection<EmailAttempt> Attempts => attempts.Values.ToArray();

    public bool FailCompletion { get; set; }

    public bool FailCreation { get; set; }

    public Task<bool> TryCreateAsync(EmailAttempt attempt, CancellationToken cancellationToken)
    {
        if (FailCreation) throw new InvalidOperationException("Store unavailable.");
        return Task.FromResult(attempts.TryAdd(attempt.AttemptId, attempt));
    }

    public Task<EmailAttempt?> FindAsync(Guid attemptId, CancellationToken cancellationToken) =>
        Task.FromResult(attempts.GetValueOrDefault(attemptId));

    public Task<bool> CompleteAsync(EmailAttempt completed, CancellationToken cancellationToken) =>
        TryResolveAsync(completed, SubmissionStatus.Pending, cancellationToken);

    public Task<bool> TryResolveAsync(EmailAttempt resolved, SubmissionStatus expected, CancellationToken cancellationToken)
    {
        if (FailCompletion) throw new InvalidOperationException("Store unavailable.");
        lock (attempts)
        {
            if (!attempts.TryGetValue(resolved.AttemptId, out var current) || current.Status != expected) return Task.FromResult(false);
            attempts[resolved.AttemptId] = resolved;
            return Task.FromResult(true);
        }
    }

    public Task<IReadOnlyList<Guid>> FindByProviderIdAsync(string transport, string messageId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(attempts.Values
            .Where(a => a.Transport == transport && a.ProviderMessageId == messageId).Select(a => a.AttemptId).Take(2).ToArray());

    public Task<bool> TryAppendAsync(Guid attemptId, RecipientDeliveryEvent delivery, CancellationToken cancellationToken) =>
        Task.FromResult(events.TryAdd((attemptId, SharpMail.Data.DeliveryIdentity.Key(delivery.Notification)), delivery));

    public Task<IReadOnlyList<RecipientDeliveryEvent>> ReadEventsAsync(Guid attemptId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RecipientDeliveryEvent>>(events.Where(e => e.Key.Attempt == attemptId).Select(e => e.Value).ToArray());

    public Task<IReadOnlyList<Guid>> SearchAsync(AttemptQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(attempts.Values.Where(query.Matches)
            .OrderByDescending(a => a.CreatedAtUtc).ThenBy(a => a.AttemptId).Take(query.Limit).Select(a => a.AttemptId).ToArray());

    public Task<bool> DeleteAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        foreach (var key in events.Keys.Where(k => k.Attempt == attemptId)) events.TryRemove(key, out _);
        return Task.FromResult(attempts.TryRemove(attemptId, out _));
    }

    public Task<int> PurgeAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken)
    {
        var old = attempts.Values.Where(a => a.CreatedAtUtc < createdBefore).Select(a => a.AttemptId).ToArray();
        foreach (var id in old) DeleteAsync(id, cancellationToken);
        return Task.FromResult(old.Length);
    }
}
