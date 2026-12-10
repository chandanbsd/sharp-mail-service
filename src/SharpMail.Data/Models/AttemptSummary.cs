using SharpMail.Data.Entities;

namespace SharpMail.Data.Models;

/// <summary>One line of a search result. Read the full record, with its events, by attempt ID.</summary>
public sealed record AttemptSummary(
    Guid AttemptId,
    string? CorrelationId,
    string Transport,
    SubmissionStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? ProviderMessageId,
    string Subject,
    IReadOnlyList<string> Recipients)
{
    public static AttemptSummary From(EmailAttempt attempt) => new(attempt.AttemptId, attempt.CorrelationId,
        attempt.Transport, attempt.Status, attempt.CreatedAtUtc, attempt.CompletedAtUtc, attempt.ProviderMessageId,
        attempt.Message.Content.Subject, [.. attempt.Message.RecipientAddresses()]);
}
