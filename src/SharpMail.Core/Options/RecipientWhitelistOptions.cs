using System.Net.Mail;

namespace SharpMail.Core.Options;

/// <summary>Settings under SharpMail:RecipientWhitelist. Every host must state a <see cref="Mode"/>.</summary>
public sealed class RecipientWhitelistOptions
{
    internal static readonly string[] KnownKeys = [nameof(Mode), nameof(Addresses), nameof(HeaderTemplateDirectory)];

    /// <summary>Off or Redirect. There is no default, so a missing setting stops the application.</summary>
    public WhitelistMode? Mode { get; set; }

    /// <summary>Addresses separated by semicolons or commas. Required, and used only, when Mode is Redirect.</summary>
    public string? Addresses { get; set; }

    /// <summary>Optional directory holding header.html.liquid and header.txt.liquid overrides.</summary>
    public string? HeaderTemplateDirectory { get; set; }

    internal IReadOnlyList<string> ParseAddresses()
    {
        var parsed = new List<string>();
        foreach (var raw in (Addresses ?? string.Empty).Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!MailAddress.TryCreate(raw, out var address) || address.Address != raw)
                throw new FormatException($"'{raw}' is not a valid email address.");
            if (!parsed.Contains(address.Address, StringComparer.OrdinalIgnoreCase)) parsed.Add(address.Address);
        }

        return parsed;
    }
}
