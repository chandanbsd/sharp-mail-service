namespace SharpMail.Data.Models;

/// <summary>What a provider reported about one recipient.</summary>
public enum DeliveryKind
{
    Delivered,
    Deferred,
    Bounced,
    Complained,
    Suppressed,
    Opened
}
