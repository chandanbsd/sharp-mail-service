using System.Security.Cryptography;
using System.Text;
using SharpMail.Data;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

/// <summary>
/// A versioned fingerprint of a submitted message. A version never changes meaning, so records written by an
/// earlier release keep matching. A new field gets a new version rather than altering this one.
/// </summary>
internal static class MessageFingerprint
{
    private const string Version = "v1";

    public static string Compute(EmailMessageInput message)
    {
        var canonical = AuditJson.Write(new
        {
            message.Sender,
            message.To,
            message.Cc,
            message.Bcc,
            message.ReplyTo,
            message.Content.Subject,
            message.Content.HtmlBody,
            message.Content.TextBody,
            Attachments = message.Attachments.Select(a => new
            {
                a.FileName,
                a.ContentType,
                a.ContentId,
                a.IsSensitive,
                ContentHash = a.Content is null ? null : Convert.ToHexString(SHA256.HashData(a.Content))
            }),
            message.Headers
        });
        return $"{Version}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))}";
    }
}
