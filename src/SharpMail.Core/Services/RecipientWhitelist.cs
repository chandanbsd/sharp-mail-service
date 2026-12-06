using System.Collections.Immutable;
using System.Net.Mail;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using SharpMail.Core.Exceptions;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

internal static partial class RecipientWhitelist
{
    private const string Key = "SharpMail:RecipientWhitelist";

    public static async Task<EmailMessageInput> ApplyAsync(IConfiguration? configuration, EmailMessageInput message,
        CancellationToken cancellationToken)
    {
        if (configuration is null) return message;

        var section = configuration.GetSection(Key);
        var children = section.GetChildren().ToArray();
        if (children.Length > 0)
            return await RedirectAsync(message, children.Select(child => int.TryParse(child.Key, out _) ? child.Value : null),
                configuration["SharpMail:WhitelistHeaderTemplateDirectory"], cancellationToken);
        return section.Value is null ? message : throw new RecipientWhitelistException();
    }

    private static async Task<EmailMessageInput> RedirectAsync(EmailMessageInput message, IEnumerable<string?> addresses,
        string? directory, CancellationToken cancellationToken)
    {
        var recipients = ImmutableArray.CreateBuilder<MailboxInput>();
        foreach (var address in addresses)
        {
            if (!MailAddress.TryCreate(address, out var parsed) || parsed.Address != address)
                throw new RecipientWhitelistException();
            recipients.Add(new(parsed.Address));
        }

        var content = message.Content;
        return message with
        {
            To = recipients.ToImmutable(),
            Cc = [],
            Bcc = [],
            Content = content with
            {
                HtmlBody = content.HtmlBody is null ? null :
                    AddHtmlHeader(content.HtmlBody, await WhitelistHeaderRenderer.RenderAsync("header.html.liquid", directory, message, HtmlEncoder.Default, cancellationToken)),
                TextBody = content.TextBody is null ? null :
                    await WhitelistHeaderRenderer.RenderAsync("header.txt.liquid", directory, message, null, cancellationToken) + content.TextBody
            }
        };
    }

    private static string AddHtmlHeader(string html, string header)
    {
        var body = BodyTag().Match(html);
        return html.Insert(body.Success ? body.Index + body.Length : 0, header);
    }

    [GeneratedRegex("""<body(?=[\s>])(?:[^>"']|"[^"]*"|'[^']*')*>""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BodyTag();
}
