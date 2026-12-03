namespace SharpMail.Templates;

public static class TemplateKey
{
    public static void Validate(string templateKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        if (templateKey.Split('/').Any(segment => segment.Length == 0 ||
            segment.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_')))
            throw new ArgumentException("Use alphanumeric template folders, hyphens or underscores.", nameof(templateKey));
    }
}
