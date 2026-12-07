namespace SharpMail.Data.Models;

/// <summary>The size limits a message must respect before it is stored or sent.</summary>
public sealed record MessageLimits(
    int MaxRecipients = MessageLimits.DefaultMaxRecipients,
    long MaxMessageBytes = MessageLimits.DefaultMaxMessageBytes)
{
    /// <summary>The default recipient limit.</summary>
    public const int DefaultMaxRecipients = 100;

    /// <summary>The default message size limit: 10 MB across bodies, headers and attachments.</summary>
    public const long DefaultMaxMessageBytes = 10L * 1024 * 1024;
}
