using Microsoft.AspNetCore.Mvc;
using SharpMail.Core.Models;
using SharpMail.Data.Models;
using SharpMail.Demo.Api.Models;
using SharpMail.Demo.Business.Services;

namespace SharpMail.Demo.Api.Controllers;

[ApiController]
public sealed class EmailAttemptsController(
    AuditedEmailWorkflow emailWorkflow) : ControllerBase
{
    [HttpPost("attempt-ids")]
    [EndpointSummary("Allocate an ID for one intentional email submission")]
    [ProducesResponseType<AttemptIdResult>(StatusCodes.Status200OK)]
    public ActionResult<AttemptIdResult> AllocateAttemptId() =>
        Ok(new AttemptIdResult(emailWorkflow.AllocateAttemptId()));

    [HttpPut("attempts/{attemptId:guid}")]
    [EndpointSummary("Submit a finalized email using the allocated attempt ID")]
    [ProducesResponseType<EmailSubmissionResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<EmailSubmissionResult>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<EmailSubmissionResult>> SubmitEmailAsync(
        Guid attemptId,
        EmailSubmissionInput submission,
        CancellationToken cancellationToken)
    {
        var result = await emailWorkflow.SubmitAsync(
            attemptId, submission.CorrelationId, submission.Message, cancellationToken);

        // A completion write can fail after SMTP has accepted the message. Return the observed outcome
        // so the caller can reconcile by attempt ID before deciding whether to send another copy.
        return result.OutcomePersisted ? Ok(result) : StatusCode(StatusCodes.Status503ServiceUnavailable, result);
    }

    [HttpGet("attempts/{attemptId:guid}")]
    [EndpointSummary("Read the original email snapshot and recipient delivery history")]
    [ProducesResponseType<EmailAuditResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EmailAuditResult>> GetAttemptAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        var audit = await emailWorkflow.GetAuditAsync(attemptId, cancellationToken);
        return audit is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Email attempt not found")
            : Ok(audit);
    }
}
