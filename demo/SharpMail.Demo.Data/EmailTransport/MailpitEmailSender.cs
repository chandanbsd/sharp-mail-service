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
        smtpMessage.Body = new BodyBuilder
        {
            HtmlBody = finalizedMessage.Content.HtmlBody,
            TextBody = finalizedMessage.Content.TextBody
        }.ToMessageBody();

        // Echo the attempt ID as transport metadata so a callback can identify the original send.
        var messageId = $"{attemptId:D}@sharpmail.invalid";
        smtpMessage.MessageId = messageId;
        smtpMessage.Headers.Add("X-SharpMail-Attempt", attemptId.ToString("D"));

        using var smtpClient = new SmtpClient();
        await smtpClient.ConnectAsync(smtpEndpoint.Host, smtpEndpoint.Port, SecureSocketOptions.None, cancellationToken);
        await smtpClient.SendAsync(new SendRequest(smtpMessage), cancellationToken);

        // SMTP acceptance completes submission. Delivery or bounce events arrive independently.
        return new EmailSendResult(Accepted: true, ProviderMessageId: messageId);
    }

    private static MailboxAddress ToMailboxAddress(MailboxInput mailbox) =>
        new(mailbox.DisplayName ?? string.Empty, mailbox.Address);
}
