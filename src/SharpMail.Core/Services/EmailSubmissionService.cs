using System.Security.Cryptography;
using System.Text;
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
    IEmailAuditDataContext dataContext,
    IEmailSender sender,
    TimeProvider clock,
    IOptions<SharpMailOptions> options) : IEmailSubmissionService
{
    public Guid NewAttemptId() => Guid.CreateVersion7();

    public async Task<EmailSubmissionResult> SubmitAsync(Guid attemptId, string? correlationId, EmailMessageInput message,
        CancellationToken cancellationToken = default)
    {
        if (attemptId == Guid.Empty) throw new ArgumentException("An attempt ID is required.");
        ArgumentNullException.ThrowIfNull(message);
        message.Validate();
        EmailMessageInput outgoing;
        try
        {
            outgoing = await RecipientWhitelist.ApplyAsync(options.Value.RecipientWhitelist, message, cancellationToken);
        }
        catch (RecipientWhitelistException)
        {
            var previous = await dataContext.FindAsync(attemptId, cancellationToken);
            if (previous is null) throw;
            return Reuse(previous, message);
        }

        var attempt = new EmailAttempt(attemptId, correlationId, sender.Transport, outgoing, clock.GetUtcNow())
        {
            OriginalMessageHash = ReferenceEquals(outgoing, message) ? null : HashMessage(message)
        };
        if (!await dataContext.TryCreateAsync(attempt, cancellationToken))
        {
            var existing = await dataContext.FindAsync(attemptId, cancellationToken)
                ?? throw new InvalidOperationException("The existing audit record could not be read.");
            return Reuse(existing, message);
        }

        EmailSendResult outcome;
        try
        {
            outcome = await sender.SubmitAsync(attemptId, outgoing, cancellationToken);
        }
        catch (Exception error)
        {
            outcome = new(false, FailureCode: error.GetType().Name);
        }

        var completedAt = clock.GetUtcNow();
        var completed = attempt with
        {
            Status = outcome.Accepted ? SubmissionStatus.Accepted : SubmissionStatus.Failed,
            CompletedAtUtc = completedAt,
            AcceptedBySdkAtUtc = outcome.Accepted ? completedAt : null,
            ProviderMessageId = outcome.ProviderMessageId,
            FailureCode = outcome.FailureCode
        };
        try
        {
            await dataContext.CompleteAsync(completed, CancellationToken.None);
            return new(completed.ToResult(), Reused: false, OutcomePersisted: true);
        }
        catch (Exception)
        {
            return new(completed.ToResult(), Reused: false, OutcomePersisted: false);
        }
    }

    private static EmailSubmissionResult Reuse(EmailAttempt existing, EmailMessageInput input)
    {
        var matches = existing.OriginalMessageHash is { } hash
            ? hash == HashMessage(input)
            : AuditJson.Write(existing.Message) == AuditJson.Write(input);
        if (!matches) throw new AttemptConflictException(existing.AttemptId);
        return new(existing.ToResult(), Reused: true, OutcomePersisted: true);
    }

    private static string HashMessage(EmailMessageInput message) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AuditJson.Write(message))));
}
