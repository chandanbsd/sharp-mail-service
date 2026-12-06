using SharpMail.Data.Models;

namespace SharpMail.Data.Entities;

public sealed record EmailAttempt(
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
    int SchemaVersion = EmailAttempt.CurrentSchemaVersion)
{
    /// <summary>The stored format this version writes and reads. A newer record is refused rather than misread.</summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>A versioned fingerprint of the message the caller submitted, used to recognise an unchanged retry.</summary>
    public string? MessageFingerprint { get; init; }

    public DateTimeOffset? ResolvedAtUtc { get; init; }

    public string? ResolutionReason { get; init; }

    public EmailAttemptResult ToResult() => new(
        AttemptId,
        CorrelationId,
        Transport,
        Message,
        CreatedAtUtc,
        Status,
        CompletedAtUtc,
        AcceptedBySdkAtUtc,
        ProviderMessageId,
        FailureCode,
        SchemaVersion,
        ResolvedAtUtc,
        ResolutionReason);
}
