namespace SharpMail.Data.Models;

/// <summary>
/// Rendered content to send. When it holds secrets, <paramref name="Redacted"/> is the copy to store instead.
/// A host that renders content itself supplies both, or leaves <paramref name="Redacted"/> empty to store the content as sent.
/// </summary>
public sealed record TemplateRenderResult(
    string Subject,
    string? HtmlBody,
    string? TextBody,
    RedactedContent? Redacted = null);
