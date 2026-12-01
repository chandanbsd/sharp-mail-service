using Microsoft.AspNetCore.Mvc;
using SharpMail.Demo.Api.Models;
using SharpMail.Demo.Business.Services;

namespace SharpMail.Demo.Api.Controllers;

[ApiController]
public sealed class DeliveryEventsController(
    AuditedEmailWorkflow emailWorkflow) : ControllerBase
{
    // A real provider adapter authenticates the callback and translates its payload before this call.
    [HttpPost("delivery-events")]
    [EndpointSummary("Record a simulated provider callback for one recipient")]
    [ProducesResponseType<DeliveryEventResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<DeliveryEventResult>> RecordDeliveryAsync(
        DeliveryEventInput callback,
        CancellationToken cancellationToken)
    {
        var appended = await emailWorkflow.RecordDeliveryAsync(
            callback.AttemptId, callback.Transport, callback.ProviderMessageId, callback.Notification, cancellationToken);

        return appended is { } wasAppended
            ? Ok(new DeliveryEventResult(wasAppended))
            : Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Delivery callback could not be matched to an email attempt");
    }
}
