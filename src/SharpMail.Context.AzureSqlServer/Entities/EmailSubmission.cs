namespace SharpMail.Context.AzureSqlServer.Entities;

internal sealed class EmailSubmission
{
    public Guid AttemptId { get; set; }

    public required string Transport { get; set; }

    public string? ProviderMessageId { get; set; }

    public required string Status { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public required string Payload { get; set; }
}
