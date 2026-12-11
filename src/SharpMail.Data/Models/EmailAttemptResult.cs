namespace SharpMail.Data.Models;

public sealed record EmailAttemptResult(
    Guid AttemptId,
    string? CorrelationId,
    string Transport,
    EmailMessageInput Message,
    DateTimeOffset CreatedAtUtc,
    SubmissionStatus Status = SubmissionStatus.Pending,
    DateTimeOffset? CompletedAtUtc = null,
    DateTimeOffset? AcceptedBySdkAtUtc = null,
    string? ProviderMessageId = null,
    string? FailureCode = null,
    int SchemaVersion = 2,
    DateTimeOffset? ResolvedAtUtc = null,
    string? ResolutionReason = null)
{
    public SubmissionStatus? SenderStatus { get; init; }

    public SubmissionStatus? ResolvedFrom { get; init; }

    public string? ResolvedBy { get; init; }
}
