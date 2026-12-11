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

    /// <summary>Identifies this use of an attempt ID across deletion and recreation.</summary>
    public Guid Generation { get; init; }

    public SubmissionStatus? SenderStatus { get; init; }

    public SubmissionStatus? ResolvedFrom { get; init; }

    public string? ResolvedBy { get; init; }

    public bool SameGeneration(EmailAttempt other) => Generation == other.Generation && CreatedAtUtc == other.CreatedAtUtc;

    public void EnsureSupported()
    {
        if (SchemaVersion > CurrentSchemaVersion)
            throw new NotSupportedException($"Attempt {AttemptId} uses unsupported schema {SchemaVersion}.");
    }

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
        ResolutionReason)
    { SenderStatus = SenderStatus, ResolvedFrom = ResolvedFrom, ResolvedBy = ResolvedBy };
}
