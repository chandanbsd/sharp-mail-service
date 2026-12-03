namespace SharpMail.Templates.Models;

public sealed record EmailTemplate(string Subject, string? HtmlBody, string? TextBody);
