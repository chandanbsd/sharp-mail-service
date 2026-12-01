using SharpMail.Core.Models;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Demo.Business.Services;

public sealed class AuditedEmailWorkflow(
    ITemplateRenderer templateRenderer,
    IEmailSubmissionService emailSubmissionService,
    IEmailAuditService emailAuditService)
{
    public Task<TemplateRenderResult> RenderPreviewAsync(
        string templateKey,
        IReadOnlyDictionary<string, string> model,
        CancellationToken cancellationToken) =>
        templateRenderer.RenderAsync(templateKey, model, cancellationToken);

    // Allocate once per intended send. The order number can correlate several independent attempts.
    public Guid AllocateAttemptId() => emailSubmissionService.NewAttemptId();

    public Task<EmailSubmissionResult> SubmitAsync(
        Guid attemptId,
        string? correlationId,
        EmailMessageInput finalizedMessage,
        CancellationToken cancellationToken)
    {
        // Pass the exact content the caller approved. SharpMail persists this snapshot before SMTP
        // submission and uses it to recognize an unchanged retry of the same attempt.
        return emailSubmissionService.SubmitAsync(attemptId, correlationId, finalizedMessage, cancellationToken);
    }

    public Task<EmailAuditResult?> GetAuditAsync(Guid attemptId, CancellationToken cancellationToken) =>
        emailAuditService.GetAsync(attemptId, cancellationToken);

    public Task<bool?> RecordDeliveryAsync(
        Guid? attemptId,
        string? transport,
        string? providerMessageId,
        DeliveryNotificationInput notification,
        CancellationToken cancellationToken)
    {
        // Prefer an echoed attempt ID. Later callbacks can also resolve by transport and provider ID.
        // A stable provider event ID and the original recipient position make redelivery idempotent.
        return emailAuditService.RecordAsync(attemptId, transport, providerMessageId, notification, cancellationToken);
    }
}
