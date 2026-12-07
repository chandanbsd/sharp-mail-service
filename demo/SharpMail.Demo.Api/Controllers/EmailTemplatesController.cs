using Microsoft.AspNetCore.Mvc;
using SharpMail.Data.Models;
using SharpMail.Demo.Api.Models;
using SharpMail.Demo.Business.Services;

namespace SharpMail.Demo.Api.Controllers;

[ApiController]
public sealed class EmailTemplatesController(
    AuditedEmailWorkflow emailWorkflow) : ControllerBase
{
    [HttpPost("preview")]
    [EndpointSummary("Render a Liquid email template before submission. Model keys listed in sensitiveKeys are stored redacted.")]
    [ProducesResponseType<TemplateRenderResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TemplateRenderResult>> PreviewAsync(
        TemplateRenderInput request,
        CancellationToken cancellationToken)
    {
        var preview = await emailWorkflow.RenderPreviewAsync(request.TemplateKey, request.Model, request.SensitiveKeys, cancellationToken);
        return Ok(preview);
    }
}
