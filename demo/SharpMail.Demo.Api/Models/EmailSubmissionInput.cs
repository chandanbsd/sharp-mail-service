using System.ComponentModel.DataAnnotations;
using SharpMail.Data.Models;

namespace SharpMail.Demo.Api.Models;

public sealed record EmailSubmissionInput(
    string? CorrelationId,
    [Required] EmailMessageInput Message);
