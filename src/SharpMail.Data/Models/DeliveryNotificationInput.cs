namespace SharpMail.Data.Models;

/// <summary>One provider report about one recipient address of an attempt.</summary>
/// <param name="EventId">The provider's stable event ID. Repeated reports of the same event and address are recorded once.</param>
/// <param name="RecipientAddress">An address from the attempt's stored To, Cc or Bcc list. Case does not matter.</param>
/// <param name="Kind">What happened.</param>
/// <param name="OccurredAtUtc">When the provider says it happened.</param>
/// <param name="Reason">An optional explanation, up to 1000 characters.</param>
public sealed record DeliveryNotificationInput(
    string EventId,
    string RecipientAddress,
    DeliveryKind Kind,
    DateTimeOffset OccurredAtUtc,
    string? Reason = null);
