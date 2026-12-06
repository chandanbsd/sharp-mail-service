using System.Collections.Immutable;
using System.Text.Encodings.Web;
using SharpMail.Core.Options;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

internal static class RecipientWhitelist
{
    public static async Task<EmailMessageInput> ApplyAsync(RecipientWhitelistOptions options, EmailMessageInput message,
        CancellationToken cancellationToken)
    {
        if (options.Mode != WhitelistMode.Redirect) return message;

        var recipients = options.Addresses.Distinct(StringComparer.OrdinalIgnoreCase).Select(address => new MailboxInput(address)).ToImmutableArray();
        var htmlHeader = message.Content.HtmlBody is null && message.Content.Redacted?.HtmlBody is null ? null :
            await WhitelistHeaderRenderer.RenderAsync("header.html.liquid", options.HeaderTemplateDirectory, message, HtmlEncoder.Default, cancellationToken);
        var textHeader = message.Content.TextBody is null && message.Content.Redacted?.TextBody is null ? null :
            await WhitelistHeaderRenderer.RenderAsync("header.txt.liquid", options.HeaderTemplateDirectory, message, null, cancellationToken);
        var content = message.Content;
        return message with
        {
            To = recipients,
            Cc = [],
            Bcc = [],
            Content = content with
            {
                HtmlBody = content.HtmlBody is null ? null : HtmlHeaderPlacement.Insert(content.HtmlBody, htmlHeader!),
                TextBody = content.TextBody is null ? null : textHeader + content.TextBody,
                Redacted = content.Redacted is { } redacted
                    ? redacted with
                    {
                        HtmlBody = redacted.HtmlBody is null ? null : HtmlHeaderPlacement.Insert(redacted.HtmlBody, htmlHeader!),
                        TextBody = redacted.TextBody is null ? null : textHeader + redacted.TextBody
                    }
                    : null
            }
        };
    }
}
