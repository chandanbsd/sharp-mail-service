using SharpMail.Core.Models;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using SharpMail.Templates.Interfaces;

namespace SharpMail.Demo.Business.Services;

public sealed class AuditedEmailWorkflow(
    ITemplateRenderer templateRenderer,
    IEmailSubmissionService emailSubmissionService,
    IEmailAuditService emailAuditService,
    IEmailAuditDataContext auditContext,
    IEmailStatePublisher? publisher = null)
{
    public Task<TemplateRenderResult> RenderPreviewAsync(
        string templateKey,
        IReadOnlyDictionary<string, string> model,
        IReadOnlyCollection<string>? sensitiveKeys,
        CancellationToken cancellationToken) =>
        // Secrets such as reset links and one-time codes are marked so the stored copy shows a placeholder.
        templateRenderer.RenderAsync(templateKey, model.ToDictionary(
            entry => entry.Key,
            entry => sensitiveKeys?.Contains(entry.Key) == true ? (object?)Sensitive.Value(entry.Value) : entry.Value), cancellationToken);

    // Allocate once per intended send. The order number can correlate several independent attempts.
    public Guid AllocateAttemptId() => emailSubmissionService.NewAttemptId();

    public async Task<EmailSubmissionResult> SubmitAsync(
        Guid attemptId,
        string? correlationId,
        EmailMessageInput finalizedMessage,
        CancellationToken cancellationToken)
    {
        // Pass the exact content the caller approved. SharpMail persists this snapshot before SMTP
        // submission and uses it to recognize an unchanged retry of the same attempt.
        var result = await emailSubmissionService.SubmitAsync(attemptId, correlationId, finalizedMessage, cancellationToken);
        if (publisher is not null && result.OutcomePersisted && !result.Reused)
            await publisher.PublishAsync(new(attemptId, result.Attempt.Status.ToString()), CancellationToken.None);
        return result;
    }

    public Task<EmailAuditResult?> GetAuditAsync(Guid attemptId, CancellationToken cancellationToken) =>
        emailAuditService.GetAsync(attemptId, cancellationToken);

    public async Task<DeliveryRecordResult> RecordDeliveryAsync(
        Guid? attemptId,
        string? transport,
        string? providerMessageId,
        DeliveryNotificationInput notification,
        CancellationToken cancellationToken)
    {
        // Prefer an echoed attempt ID. Later callbacks can also resolve by transport and provider ID.
        // A stable provider event ID and the original recipient position make redelivery idempotent.
        if (publisher is not null && attemptId is null)
        {
            attemptId = await auditContext.ResolveProviderAttemptAsync(transport, providerMessageId, cancellationToken);
            if (attemptId is null) return DeliveryRecordResult.Unmatched;
        }

        var recorded = await emailAuditService.RecordAsync(attemptId, transport, providerMessageId, notification, cancellationToken);
        if (publisher is not null && recorded == DeliveryRecordResult.Recorded)
            await publisher.PublishAsync(new(attemptId!.Value, notification.Kind.ToString(),
                notification.RecipientAddress.ToLowerInvariant(), notification.EventId), CancellationToken.None);
        return recorded;
    }
}
