using SharpMail.Data.Models;

namespace SharpMail.Templates;

public static class RenderedEmail
{
    /// <summary>
    /// Builds the rendered content, checking its subject and bodies. Pass the copy to store as <paramref name="redacted"/>
    /// when the content holds secrets. It is dropped when it matches the content to send.
    /// </summary>
    public static TemplateRenderResult Create(string subject, string? htmlBody, string? textBody, RedactedContent? redacted = null)
    {
        subject = CleanSubject(subject);
        if (htmlBody is null && textBody is null)
            throw new ArgumentException("Template requires a body.");
        if (redacted is not null)
        {
            redacted = redacted with { Subject = CleanSubject(redacted.Subject) };
            if (redacted == new RedactedContent(subject, htmlBody, textBody)) redacted = null;
        }

        return new(subject, htmlBody, textBody, redacted);
    }

    private static string CleanSubject(string subject)
    {
        subject = subject.TrimEnd('\r', '\n');
        if (string.IsNullOrWhiteSpace(subject) || subject.IndexOfAny(['\r', '\n']) >= 0)
            throw new ArgumentException("Rendered subject must occupy one line.");
        return subject;
    }
}
