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
    IReadOnlyList<string> Recipients);
