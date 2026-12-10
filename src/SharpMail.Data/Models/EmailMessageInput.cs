using System.Collections.Immutable;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;

namespace SharpMail.Data.Models;

public sealed partial record EmailMessageInput(
    MailboxInput Sender,
    ImmutableArray<MailboxInput> To,
    ImmutableArray<MailboxInput> Cc,
    ImmutableArray<MailboxInput> Bcc,
    MailboxInput? ReplyTo,
    TemplateRenderResult Content,
    ImmutableArray<AttachmentInput> Attachments = default,
    ImmutableArray<HeaderInput> Headers = default)
{
    private static readonly HashSet<string> ReservedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "From", "To", "Cc", "Bcc", "Subject", "Reply-To", "Sender", "Date", "Message-ID", "MIME-Version",
        "Content-Type", "Content-Transfer-Encoding", "Content-Disposition", "Content-ID", "Return-Path", "Received"
    };

    /// <summary>The distinct recipient addresses across To, Cc and Bcc, lower-cased.</summary>
    public IEnumerable<string> RecipientAddresses() =>
        To.Concat(Cc).Concat(Bcc).Select(m => m.Address.ToLowerInvariant()).Distinct();

    /// <summary>Replaces omitted lists with empty ones and fills in attachment sizes.</summary>
    public EmailMessageInput Normalize() => this with
    {
        To = To.IsDefault ? [] : To,
        Cc = Cc.IsDefault ? [] : Cc,
        Bcc = Bcc.IsDefault ? [] : Bcc,
        Headers = Headers.IsDefault ? [] : Headers,
        Attachments = Attachments.IsDefault ? [] : [.. Attachments.Select(a => a is null
            ? throw new ArgumentException("Attachment entries cannot be null.")
            : a with { Length = a.Content?.LongLength ?? a.Length })]
    };

    /// <summary>True when the message holds secrets: redacted content, or an attachment marked sensitive.</summary>
    public bool HasSensitiveContent => Content.Redacted is not null || Attachments.Any(a => a.IsSensitive);

    /// <summary>The size counted against <see cref="MessageLimits.MaxMessageBytes"/>.</summary>
    public long SizeInBytes() =>
        Encoding.UTF8.GetByteCount(Content.Subject) + (Content.HtmlBody is null ? 0 : Encoding.UTF8.GetByteCount(Content.HtmlBody))
        + (Content.TextBody is null ? 0 : Encoding.UTF8.GetByteCount(Content.TextBody))
        + Headers.Sum(h => (long)Encoding.UTF8.GetByteCount(h.Name) + Encoding.UTF8.GetByteCount(h.Value))
        + Attachments.Sum(a => a.Length);

    /// <summary>Checks a normalized message. Throws <see cref="ArgumentException"/> when it cannot be sent.</summary>
    public void Validate(MessageLimits limits)
    {
        ArgumentNullException.ThrowIfNull(Sender);
        ArgumentNullException.ThrowIfNull(Content);
        ArgumentNullException.ThrowIfNull(limits);
        var count = To.Length + Cc.Length + Bcc.Length;
        if (count == 0) throw new ArgumentException("Supply at least one recipient.");
        if (count > limits.MaxRecipients) throw new ArgumentException($"A message may have at most {limits.MaxRecipients} recipients.");
        if (string.IsNullOrWhiteSpace(Content.Subject) || Content.Subject.IndexOfAny(['\r', '\n']) >= 0)
            throw new ArgumentException("A single-line subject is required.");
        if (Content.HtmlBody is null && Content.TextBody is null)
            throw new ArgumentException("Supply an HTML or plain-text body.");
        foreach (var mailbox in To.Concat(Cc).Concat(Bcc).Append(Sender).Concat(ReplyTo is null ? [] : new[] { ReplyTo }))
        {
            if (mailbox is null || !MailAddress.TryCreate(mailbox.Address, out var parsed)
                || parsed.Address != mailbox.Address || mailbox.DisplayName?.IndexOfAny(['\r', '\n']) >= 0)
                throw new ArgumentException("Invalid mailbox.");
        }

        ValidateRedactedContent();
        ValidateHeaders();
        ValidateAttachments();
        var size = SizeInBytes();
        var storedSize = Content.Redacted is { } redacted
            ? (this with { Content = new(redacted.Subject, redacted.HtmlBody, redacted.TextBody) }).SizeInBytes()
            : size;
        if (Math.Max(size, storedSize) > limits.MaxMessageBytes)
            throw new ArgumentException($"A message may not exceed {limits.MaxMessageBytes} bytes in total.");
    }

    private void ValidateRedactedContent()
    {
        if (Content.Redacted is not { } redacted) return;
        if (string.IsNullOrWhiteSpace(redacted.Subject) || redacted.Subject.IndexOfAny(['\r', '\n']) >= 0)
            throw new ArgumentException("The redacted copy needs a single-line subject.");
        if ((redacted.HtmlBody is null) != (Content.HtmlBody is null) || (redacted.TextBody is null) != (Content.TextBody is null))
            throw new ArgumentException("The redacted copy must have the same bodies as the content to send.");
    }

    private void ValidateHeaders()
    {
        foreach (var header in Headers)
        {
            if (header?.Name is null || !HeaderName().IsMatch(header.Name))
                throw new ArgumentException("Invalid header name.");
            if (ReservedHeaders.Contains(header.Name) || header.Name.StartsWith("X-SharpMail-", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"The header {header.Name} is set by SharpMail or the message itself.");
            if (header.Value is null || header.Value.Length > 998 || header.Value.IndexOfAny(['\r', '\n']) >= 0)
                throw new ArgumentException($"The value of header {header.Name} must be a single line of at most 998 characters.");
        }
    }

    private void ValidateAttachments()
    {
        var contentIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attachment in Attachments)
        {
            if (attachment is null || string.IsNullOrWhiteSpace(attachment.FileName) || attachment.FileName.Length > 255
                || attachment.FileName.IndexOfAny(['/', '\\', '\r', '\n', '\0']) >= 0)
                throw new ArgumentException("An attachment needs a file name without a path.");
            if (!MediaTypeHeaderValue.TryParse(attachment.ContentType, out _))
                throw new ArgumentException($"The attachment {attachment.FileName} needs a valid content type.");
            if (attachment.Content is null) throw new ArgumentException($"The attachment {attachment.FileName} has no content.");
            if (attachment.ContentId is { } id && (id.Length is 0 or > 200 || id.Any(c => char.IsWhiteSpace(c) || c is '<' or '>') || !contentIds.Add(id)))
                throw new ArgumentException($"The content ID of {attachment.FileName} must be unique and contain no spaces or angle brackets.");
        }
    }

    [GeneratedRegex(@"^[!#$%&'*+\-.^_`|~0-9A-Za-z]{1,100}\z")]
    private static partial Regex HeaderName();
}
