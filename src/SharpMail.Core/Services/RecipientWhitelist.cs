using System.Collections.Immutable;
using System.Net;
using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using SharpMail.Core.Exceptions;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

internal static partial class RecipientWhitelist
{
    private const string Key = "SharpMail:RecipientWhitelist";

    public static EmailMessageInput Apply(IConfiguration? configuration, EmailMessageInput message)
    {
        if (configuration is null) return message;

        // Treat each provider's array as a unit. Indexed merging could retain recipients
        // from a longer, lower-priority whitelist after an environment override.
        if (configuration is IConfigurationRoot root)
        {
            foreach (var provider in root.Providers.Reverse())
            {
                var keys = provider.GetChildKeys([], Key).ToArray();
                if (keys.Length > 0)
                    return Redirect(message, keys.Select(key =>
                        int.TryParse(key, out _) && provider.TryGet($"{Key}:{key}", out var value) ? value : null));
                if (provider.TryGet(Key, out var scalar))
                    return scalar is null ? message : throw new RecipientWhitelistException();
            }
            return message;
        }

        var section = configuration.GetSection(Key);
        var children = section.GetChildren().ToArray();
        if (children.Length > 0)
            return Redirect(message, children.Select(child => int.TryParse(child.Key, out _) ? child.Value : null));
        return section.Value is null ? message : throw new RecipientWhitelistException();
    }

    private static EmailMessageInput Redirect(EmailMessageInput message, IEnumerable<string?> addresses)
    {
        var recipients = ImmutableArray.CreateBuilder<MailboxInput>();
        foreach (var address in addresses)
        {
            if (!MailAddress.TryCreate(address, out var parsed) || parsed.Address != address)
                throw new RecipientWhitelistException();
            recipients.Add(new(parsed.Address));
        }

        static string Join(ImmutableArray<MailboxInput> list) => string.Join(", ", list.Select(m => m.Address));
        string[] lines = [$"Original To: {Join(message.To)}", $"Original Cc: {Join(message.Cc)}", $"Original Bcc: {Join(message.Bcc)}"];
        var content = message.Content;
        return message with
        {
            To = recipients.ToImmutable(),
            Cc = [],
            Bcc = [],
            Content = content with
            {
                HtmlBody = content.HtmlBody is null ? null :
                    AddHtmlHeader(content.HtmlBody, lines),
                TextBody = content.TextBody is null ? null : $"{string.Join("\n", lines)}\n\n{content.TextBody}"
            }
        };
    }

    private static string AddHtmlHeader(string html, string[] lines)
    {
        var header = $"<div>{string.Join("<br>", lines.Select(WebUtility.HtmlEncode))}</div>\n";
        var body = BodyTag().Match(html);
        return html.Insert(body.Success ? body.Index + body.Length : 0, header);
    }

    [GeneratedRegex("""<body(?=[\s>])(?:[^>"']|"[^"]*"|'[^']*')*>""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BodyTag();
}
