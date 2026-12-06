
namespace SharpMail.Core.Options;

/// <summary>Settings under SharpMail:RecipientWhitelist. Every host must state a <see cref="Mode"/>.</summary>
public sealed class RecipientWhitelistOptions
{
    internal static readonly string[] KnownKeys = [nameof(Mode), nameof(Addresses), nameof(HeaderTemplateDirectory)];

    /// <summary>Off or Redirect. There is no default, so a missing setting stops the application.</summary>
    public WhitelistMode? Mode { get; set; }

    /// <summary>The only addresses mail goes to when Mode is Redirect. At least one is required then, and they are ignored otherwise.</summary>
    public string[] Addresses { get; set; } = [];

    /// <summary>Optional directory holding header.html.liquid and header.txt.liquid overrides.</summary>
    public string? HeaderTemplateDirectory { get; set; }
}
