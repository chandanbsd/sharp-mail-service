namespace SharpMail.Data.Models;

/// <summary>The copy of a message's content that is stored, with secrets replaced by a placeholder.</summary>
public sealed record RedactedContent(
    string Subject,
    string? HtmlBody,
    string? TextBody);
