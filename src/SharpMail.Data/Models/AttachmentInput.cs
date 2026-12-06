namespace SharpMail.Data.Models;

/// <summary>A file attached to a message, or an inline image referenced from the HTML body by <paramref name="ContentId"/>.</summary>
/// <param name="FileName">A file name without a path.</param>
/// <param name="ContentType">A media type such as application/pdf.</param>
/// <param name="Content">The file bytes. A stored copy can omit them when the attachment is sensitive.</param>
/// <param name="ContentId">Makes the attachment an inline image, referenced as cid:value in the HTML body.</param>
/// <param name="IsSensitive">Marks content that must not be stored. The audit keeps the name, size and type only.</param>
/// <param name="Length">The size in bytes. SharpMail fills this in from <paramref name="Content"/>.</param>
public sealed record AttachmentInput(
    string FileName,
    string ContentType,
    byte[]? Content,
    string? ContentId = null,
    bool IsSensitive = false,
    long Length = 0);
