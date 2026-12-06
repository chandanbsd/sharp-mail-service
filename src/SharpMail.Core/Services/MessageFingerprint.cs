using System.Security.Cryptography;
using System.Text;
using SharpMail.Data;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

/// <summary>
/// A versioned fingerprint of a submitted message. A version never changes meaning, so records written by an
/// earlier release keep matching. A new field gets a new version rather than altering this one.
/// A message with sensitive content is fingerprinted with a keyed hash, so the stored value reveals nothing about a short secret.
/// </summary>
internal static class MessageFingerprint
{
    private const string Version = "v1";

    public static string Compute(EmailMessageInput message, string? key)
    {
        var canonical = Encoding.UTF8.GetBytes(AuditJson.Write(new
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
        }));
        if (!message.HasSensitiveContent) return $"{Version}:sha256:{Convert.ToHexString(SHA256.HashData(canonical))}";
        if (string.IsNullOrEmpty(key))
            throw new InvalidOperationException("Set SharpMail:FingerprintKey to send content that contains sensitive values.");
        return $"{Version}:hmac:{Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), canonical))}";
    }
}
