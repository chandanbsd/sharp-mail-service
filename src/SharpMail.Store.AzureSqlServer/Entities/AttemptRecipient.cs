namespace SharpMail.Store.AzureSqlServer.Entities;

internal sealed class AttemptRecipient
{
    public Guid AttemptId { get; set; }

    public required string Address { get; set; }
}
