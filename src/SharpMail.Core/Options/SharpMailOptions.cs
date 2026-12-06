namespace SharpMail.Core.Options;

/// <summary>Settings under the SharpMail configuration section.</summary>
public sealed class SharpMailOptions
{
    /// <summary>The configuration section these options bind to.</summary>
    public const string SectionName = "SharpMail";

    internal static readonly string[] KnownKeys = [nameof(RecipientWhitelist)];

    /// <summary>Recipient whitelist settings.</summary>
    public RecipientWhitelistOptions RecipientWhitelist { get; set; } = new();
}
