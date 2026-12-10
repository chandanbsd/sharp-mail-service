using SharpMail.Data.Models;

namespace SharpMail.Core.Options;

/// <summary>Settings under the SharpMail configuration section.</summary>
public sealed class SharpMailOptions
{
    /// <summary>The configuration section these options bind to.</summary>
    public const string SectionName = "SharpMail";

    internal static readonly string[] KnownKeys = [nameof(RecipientWhitelist), nameof(MaxRecipients), nameof(MaxMessageBytes), nameof(FingerprintKey), nameof(PreviousFingerprintKeys)];

    /// <summary>Recipient whitelist settings.</summary>
    public RecipientWhitelistOptions RecipientWhitelist { get; set; } = new();

    /// <summary>The most recipients, across To, Cc and Bcc, one message may have. Defaults to 100.</summary>
    public int MaxRecipients { get; set; } = MessageLimits.DefaultMaxRecipients;

    /// <summary>The most bytes one message may hold across bodies, headers and attachments. Defaults to 10 MB.</summary>
    public long MaxMessageBytes { get; set; } = MessageLimits.DefaultMaxMessageBytes;

    /// <summary>
    /// A secret of at least 16 characters used to fingerprint messages that hold sensitive content, so a stored fingerprint
    /// cannot be used to guess a short secret such as a one-time code. Required to send such messages.
    /// </summary>
    public string? FingerprintKey { get; set; }

    /// <summary>Retired verification keys retained for the retry window. New attempts use FingerprintKey.</summary>
    public string[] PreviousFingerprintKeys { get; set; } = [];

    internal MessageLimits Limits => new(MaxRecipients, MaxMessageBytes);
}
