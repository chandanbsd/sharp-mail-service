using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

/// <summary>Splits a message into the content that is sent and the copy that is stored.</summary>
internal static class MessageRedaction
{
    public static EmailMessageInput ForSending(EmailMessageInput message) =>
        message with
        {
            Content = message.Content with { Redacted = null },
            Attachments = [.. message.Attachments.Select(a => a with { Content = a.Content!.ToArray() })]
        };

    public static EmailMessageInput ForAudit(EmailMessageInput message)
    {
        var content = message.Content.Redacted is { } redacted
            ? new TemplateRenderResult(redacted.Subject, redacted.HtmlBody, redacted.TextBody)
            : message.Content with { Redacted = null };
        return message with
        {
            Content = content,
            Attachments = [.. message.Attachments.Select(a => a.IsSensitive ? a with { Content = null } : a)]
        };
    }
}
