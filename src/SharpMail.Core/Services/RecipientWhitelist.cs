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
        var content = message.Content;
        return message with
        {
            To = recipients,
            Cc = [],
            Bcc = [],
            Content = content with
            {
                HtmlBody = content.HtmlBody is null ? null :
                    HtmlHeaderPlacement.Insert(content.HtmlBody, await WhitelistHeaderRenderer.RenderAsync("header.html.liquid", options.HeaderTemplateDirectory, message, HtmlEncoder.Default, cancellationToken)),
                TextBody = content.TextBody is null ? null :
                    await WhitelistHeaderRenderer.RenderAsync("header.txt.liquid", options.HeaderTemplateDirectory, message, null, cancellationToken) + content.TextBody
            }
        };
    }
}
