using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SharpMail.Core.Exceptions;
using SharpMail.Core.Models;
using SharpMail.Core.Options;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

internal sealed class EmailSubmissionService(
    IEmailAuditStore dataContext,
    IEmailSender sender,
    TimeProvider clock,
    IOptions<SharpMailOptions> options,
    ILogger<EmailSubmissionService>? optionalLogger = null) : IEmailSubmissionService
{
    private readonly ILogger logger = (ILogger?)optionalLogger ?? NullLogger.Instance;

    public Guid NewAttemptId() => Guid.CreateVersion7();

    public async Task<EmailSubmissionResult> SubmitAsync(Guid attemptId, string? correlationId, EmailMessageInput message,
        CancellationToken cancellationToken = default)
    {
        if (attemptId == Guid.Empty) throw new ArgumentException("An attempt ID is required.");
        ArgumentNullException.ThrowIfNull(message);
        message = message.Normalize();
        message.Validate(options.Value.Limits);
        if (correlationId is { Length: > AuditLimits.MaxCorrelationIdLength })
            throw new ArgumentException($"A correlation ID may not exceed {AuditLimits.MaxCorrelationIdLength} characters.");
        if (string.IsNullOrWhiteSpace(sender.Transport) || sender.Transport.Length > AuditLimits.MaxTransportLength)
            throw new InvalidOperationException($"A sender transport name must be 1 to {AuditLimits.MaxTransportLength} characters.");

        message = message with { Attachments = [.. message.Attachments.Select(a => a with { Content = a.Content!.ToArray() })] };
        var fingerprint = MessageFingerprint.Compute(message, options.Value.FingerprintKey);
        EmailMessageInput outgoing;
        try
        {
            outgoing = await RecipientWhitelist.ApplyAsync(options.Value.RecipientWhitelist, message, cancellationToken);
        }
        catch (RecipientWhitelistException)
        {
            var previous = await dataContext.FindAsync(attemptId, cancellationToken);
            if (previous is null) throw;
            return Reuse(previous, fingerprint, message);
        }

        if (!ReferenceEquals(message, outgoing)) outgoing.Validate(options.Value.Limits);
        var attempt = new EmailAttempt(attemptId, correlationId, sender.Transport, MessageRedaction.ForAudit(outgoing), clock.GetUtcNow())
        {
            Generation = Guid.NewGuid(),
            MessageFingerprint = fingerprint
        };
        if (!await dataContext.TryCreateAsync(attempt, cancellationToken))
        {
            var existing = await dataContext.FindAsync(attemptId, cancellationToken)
                ?? throw new InvalidOperationException("The existing audit record could not be read.");
            return Reuse(existing, fingerprint, message);
        }

        var completed = await SendAsync(attempt, MessageRedaction.ForSending(outgoing), cancellationToken);
        try
        {
            if (await dataContext.CompleteAsync(completed, CancellationToken.None))
                return new(completed.ToResult(), Reused: false, OutcomePersisted: true);
            var current = await dataContext.FindAsync(attemptId, CancellationToken.None);
            if (current is { ResolvedAtUtc: not null, SenderStatus: null } && current.SameGeneration(attempt))
            {
                current.EnsureSupported();
                var merged = current with
                {
                    SenderStatus = completed.Status,
                    ProviderMessageId = completed.ProviderMessageId,
                    FailureCode = completed.FailureCode,
                    CompletedAtUtc = completed.CompletedAtUtc,
                    AcceptedBySdkAtUtc = completed.AcceptedBySdkAtUtc
                };
                if (await dataContext.TryResolveAsync(merged, current.Status, CancellationToken.None))
                    return new(merged.ToResult(), Reused: false, OutcomePersisted: true);
            }
            logger.LogWarning("Attempt {AttemptId} was no longer Pending, so its outcome {Status} was not recorded", attemptId, completed.Status);
        }
        catch (Exception error)
        {
            logger.LogError("Could not record the outcome {Status} of attempt {AttemptId} ({ErrorType})", completed.Status, attemptId, error.GetType().Name);
        }

        return new(completed.ToResult(), Reused: false, OutcomePersisted: false);
    }

    private async Task<EmailAttempt> SendAsync(EmailAttempt attempt, EmailMessageInput outgoing, CancellationToken cancellationToken)
    {
        SubmissionStatus status;
        EmailSendResult outcome;
        try
        {
            outcome = await sender.SubmitAsync(attempt.AttemptId, outgoing, cancellationToken);
            if (!outcome.Accepted) logger.LogWarning("Sender {Transport} rejected attempt {AttemptId}", attempt.Transport, attempt.AttemptId);
            status = outcome.Accepted ? SubmissionStatus.Accepted : SubmissionStatus.Failed;
        }
        catch (Exception error)
        {
            // An exception, timeout or cancellation does not prove the message was not sent.
            logger.LogError("Sender {Transport} did not report an outcome for attempt {AttemptId} ({ErrorType})", attempt.Transport, attempt.AttemptId, error.GetType().Name);
            outcome = new(false, FailureCode: error.GetType().Name);
            status = SubmissionStatus.Unknown;
        }

        var providerId = outcome.ProviderMessageId;
        if (providerId is { Length: > AuditLimits.MaxProviderMessageIdLength })
        {
            logger.LogWarning("Attempt {AttemptId} has a provider message ID over {Limit} characters; it is not stored", attempt.AttemptId, AuditLimits.MaxProviderMessageIdLength);
            providerId = null;
        }

        var completedAt = clock.GetUtcNow();
        return attempt with
        {
            Status = status,
            SenderStatus = status,
            CompletedAtUtc = completedAt,
            AcceptedBySdkAtUtc = status == SubmissionStatus.Accepted ? completedAt : null,
            ProviderMessageId = providerId,
            FailureCode = outcome.FailureCode
        };
    }

    private EmailSubmissionResult Reuse(EmailAttempt existing, string fingerprint, EmailMessageInput message)
    {
        if (existing.SchemaVersion > EmailAttempt.CurrentSchemaVersion)
            throw new NotSupportedException($"Attempt {existing.AttemptId} was written by a newer SharpMail (schema {existing.SchemaVersion}).");
        if (existing.MessageFingerprint != fingerprint && !(message.HasSensitiveContent && options.Value.PreviousFingerprintKeys.Any(
                key => MessageFingerprint.Compute(message, key) == existing.MessageFingerprint)))
            throw new AttemptConflictException(existing.AttemptId);
        return new(existing.ToResult(), Reused: true, OutcomePersisted: true);
    }
}
