namespace SharpMail.Data.Models;

/// <summary>A position in search results. Set it as <see cref="AttemptQuery.After"/> to read the next page.</summary>
public sealed record AttemptCursor(DateTimeOffset CreatedAtUtc, Guid AttemptId)
{
    /// <summary>The position just after the last result of a page.</summary>
    public static AttemptCursor From(AttemptSummary last) => new(last.CreatedAtUtc, last.AttemptId);
}
