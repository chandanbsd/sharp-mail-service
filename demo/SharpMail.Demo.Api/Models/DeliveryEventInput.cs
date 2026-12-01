using System.ComponentModel.DataAnnotations;
using SharpMail.Data.Models;

namespace SharpMail.Demo.Api.Models;

public sealed record DeliveryEventInput(
    Guid? AttemptId,
    string? Transport,
    string? ProviderMessageId,
    [Required] DeliveryNotificationInput Notification);
