using Microsoft.AspNetCore.Mvc;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Demo.Api.Models;

namespace SharpMail.Demo.Api.Controllers;

[ApiController]
public sealed class DemoEndpointController(
    IConfiguration configuration,
    IEmailSender emailSender) : ControllerBase
{
    [HttpGet("/")]
    [EndpointSummary("Identify the audit sink and email transport used by this instance")]
    [ProducesResponseType<DemoEndpointResult>(StatusCodes.Status200OK)]
    public ActionResult<DemoEndpointResult> GetDemoEndpoint() =>
        Ok(new DemoEndpointResult(configuration["EmailAudit:Sink"]!, emailSender.Transport));
}
