using SharpMail.Data.Models;

namespace SharpMail.Core.Options;

/// <summary>Settings under the SharpMail configuration section.</summary>
public sealed class SharpMailOptions
{
    /// <summary>The configuration section these options bind to.</summary>
    public const string SectionName = "SharpMail";

    internal static readonly string[] KnownKeys = [nameof(RecipientWhitelist), nameof(MaxRecipients), nameof(MaxMessageBytes)];

    /// <summary>Recipient whitelist settings.</summary>
    public RecipientWhitelistOptions RecipientWhitelist { get; set; } = new();

    /// <summary>The most recipients, across To, Cc and Bcc, one message may have. Defaults to 100.</summary>
    public int MaxRecipients { get; set; } = MessageLimits.DefaultMaxRecipients;

    /// <summary>The most bytes one message may hold across bodies, headers and attachments. Defaults to 10 MB.</summary>
    public long MaxMessageBytes { get; set; } = MessageLimits.DefaultMaxMessageBytes;

    internal MessageLimits Limits => new(MaxRecipients, MaxMessageBytes);
}
