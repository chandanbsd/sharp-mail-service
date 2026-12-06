namespace SharpMail.Data;

/// <summary>Length limits every audit store can hold.</summary>
public static class AuditLimits
{
    /// <summary>Longest transport name.</summary>
    public const int MaxTransportLength = 128;

    /// <summary>Longest provider message ID.</summary>
    public const int MaxProviderMessageIdLength = 256;

    /// <summary>Longest correlation ID.</summary>
    public const int MaxCorrelationIdLength = 256;

    /// <summary>Longest resolution reason.</summary>
    public const int MaxReasonLength = 1000;
}
