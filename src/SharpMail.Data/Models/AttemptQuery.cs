using SharpMail.Data.Entities;

namespace SharpMail.Data.Models;

/// <summary>
/// Finds attempts, newest first. Every filter given must match. Correlation IDs compare exactly,
/// addresses ignore case, and a date range includes <see cref="CreatedFrom"/> and excludes <see cref="CreatedBefore"/>.
/// Combine <see cref="Status"/> with <see cref="CreatedBefore"/> to list attempts left Pending or Unknown.
/// </summary>
public sealed record AttemptQuery(
    string? CorrelationId = null,
    string? RecipientAddress = null,
    SubmissionStatus? Status = null,
    DateTimeOffset? CreatedFrom = null,
    DateTimeOffset? CreatedBefore = null,
    int Limit = AttemptQuery.DefaultLimit)
{
    public const int DefaultLimit = 50;

    public const int MaxLimit = 500;

    /// <summary>
    /// Returns only results that follow this position. To read every match, pass the last result of each page,
    /// with the same filters, until a page comes back empty.
    /// </summary>
    public AttemptCursor? After { get; init; }

    /// <summary>Checks the query and lower-cases the address. Throws <see cref="ArgumentException"/> for a bad query.</summary>
    public AttemptQuery Normalize()
    {
        if (Limit is < 1 or > MaxLimit) throw new ArgumentException($"The limit must be between 1 and {MaxLimit}.", nameof(Limit));
        if (Status is { } status && !Enum.IsDefined(status)) throw new ArgumentException("Unknown status.", nameof(Status));
        if (CorrelationId is { Length: > AuditLimits.MaxCorrelationIdLength })
            throw new ArgumentException($"A correlation ID may not exceed {AuditLimits.MaxCorrelationIdLength} characters.", nameof(CorrelationId));
        if (CreatedFrom is { } from && CreatedBefore is { } before && from >= before)
            throw new ArgumentException("The start of the date range must be before its end.", nameof(CreatedFrom));
        return this with
        {
            CorrelationId = string.IsNullOrEmpty(CorrelationId) ? null : CorrelationId,
            RecipientAddress = string.IsNullOrWhiteSpace(RecipientAddress) ? null : RecipientAddress.Trim().ToLowerInvariant(),
            CreatedFrom = CreatedFrom?.ToUniversalTime(),
            CreatedBefore = CreatedBefore?.ToUniversalTime(),
            After = After is null ? null : After with { CreatedAtUtc = After.CreatedAtUtc.ToUniversalTime() }
        };
    }

    /// <summary>Whether an attempt satisfies the filters. Expects a normalized query.</summary>
    public bool Matches(EmailAttempt attempt) =>
        (CorrelationId is null || attempt.CorrelationId == CorrelationId) &&
        (Status is null || attempt.Status == Status) &&
        (CreatedFrom is null || attempt.CreatedAtUtc >= CreatedFrom) &&
        (CreatedBefore is null || attempt.CreatedAtUtc < CreatedBefore) &&
        (After is null || attempt.CreatedAtUtc < After.CreatedAtUtc ||
            (attempt.CreatedAtUtc == After.CreatedAtUtc && attempt.AttemptId.CompareTo(After.AttemptId) > 0)) &&
        (RecipientAddress is null || attempt.Message.RecipientAddresses().Contains(RecipientAddress));
}
