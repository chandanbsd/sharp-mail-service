using SharpMail.Data.Models;

namespace SharpMail.Templates;

public static class RenderedEmail
{
    public static TemplateRenderResult Create(string subject, string? htmlBody, string? textBody)
    {
        subject = subject.TrimEnd('\r', '\n');
        if (string.IsNullOrWhiteSpace(subject) || subject.IndexOfAny(['\r', '\n']) >= 0)
            throw new ArgumentException("Rendered subject must occupy one line.");
        if (htmlBody is null && textBody is null)
            throw new ArgumentException("Template requires a body.");
        return new(subject, htmlBody, textBody);
    }
}
