namespace SharpMail.Store.AzureSqlServer.Entities;

internal sealed class EmailSubmission
{
    public Guid AttemptId { get; set; }

    public required string Transport { get; set; }

    public string? ProviderMessageId { get; set; }

    public required string Status { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>What a search shows, kept apart so listing attempts does not read their messages.</summary>
    public string? Summary { get; set; }

    public required string Payload { get; set; }
}
