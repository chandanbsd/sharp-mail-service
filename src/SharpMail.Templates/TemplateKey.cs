namespace SharpMail.Templates;

public static class TemplateKey
{
    /// <summary>
    /// Keys are lowercase letters, digits, hyphens and underscores in slash-separated folders. Allowing one case only
    /// keeps a key meaning the same template whether it lives in files, SQL, Blob, Cosmos or compiled Razor views.
    /// </summary>
    public static void Validate(string templateKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        if (templateKey.Split('/').Any(segment => segment.Length == 0 ||
            segment.Any(c => !(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c)) && c is not '-' and not '_')))
            throw new ArgumentException("Use lowercase letters, digits, hyphens or underscores in template folders.", nameof(templateKey));
    }
}
