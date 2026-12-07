using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using SharpMail.Core.Models;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Demo.Data.EmailTransport;

internal sealed class MailpitEmailSender(
    MailpitSmtpEndpoint smtpEndpoint) : IEmailSender
{
    public string Transport => "local-mailpit";

    public async Task<EmailSendResult> SubmitAsync(
        Guid attemptId,
        EmailMessageInput finalizedMessage,
        CancellationToken cancellationToken)
    {
        using var smtpMessage = new MimeMessage();
        smtpMessage.From.Add(ToMailboxAddress(finalizedMessage.Sender));
        smtpMessage.To.AddRange(finalizedMessage.To.Select(ToMailboxAddress));
        smtpMessage.Cc.AddRange(finalizedMessage.Cc.Select(ToMailboxAddress));
        smtpMessage.Bcc.AddRange(finalizedMessage.Bcc.Select(ToMailboxAddress));
        if (finalizedMessage.ReplyTo is { } replyTo)
        {
            smtpMessage.ReplyTo.Add(ToMailboxAddress(replyTo));
        }

        smtpMessage.Subject = finalizedMessage.Content.Subject;
        var body = new BodyBuilder
        {
            HtmlBody = finalizedMessage.Content.HtmlBody,
            TextBody = finalizedMessage.Content.TextBody
        };
        foreach (var attachment in finalizedMessage.Attachments)
        {
            var contentType = MimeKit.ContentType.Parse(attachment.ContentType);
            if (attachment.ContentId is { } contentId)
                body.LinkedResources.Add(attachment.FileName, attachment.Content!, contentType).ContentId = contentId;
            else
                body.Attachments.Add(attachment.FileName, attachment.Content!, contentType);
        }

        smtpMessage.Body = body.ToMessageBody();
        foreach (var header in finalizedMessage.Headers) smtpMessage.Headers.Add(header.Name, header.Value);

        // Echo the attempt ID as transport metadata so a callback can identify the original send.
        var messageId = $"{attemptId:D}@sharpmail.invalid";
        smtpMessage.MessageId = messageId;
        smtpMessage.Headers.Add("X-SharpMail-Attempt", attemptId.ToString("D"));

        using var smtpClient = new SmtpClient();
        try
        {
            await smtpClient.ConnectAsync(smtpEndpoint.Host, smtpEndpoint.Port, SecureSocketOptions.None, cancellationToken);
            await smtpClient.SendAsync(new SendRequest(smtpMessage), cancellationToken);
        }
        catch (SmtpCommandException error) when ((int)error.StatusCode >= 500)
        {
            // A permanent SMTP refusal is an explicit rejection. Timeouts and dropped connections stay unknown.
            return new EmailSendResult(Accepted: false, FailureCode: $"smtp-{(int)error.StatusCode}");
        }

        // SMTP acceptance completes submission. Delivery or bounce events arrive independently.
        return new EmailSendResult(Accepted: true, ProviderMessageId: messageId);
    }

    private static MailboxAddress ToMailboxAddress(MailboxInput mailbox) =>
        new(mailbox.DisplayName ?? string.Empty, mailbox.Address);
}
