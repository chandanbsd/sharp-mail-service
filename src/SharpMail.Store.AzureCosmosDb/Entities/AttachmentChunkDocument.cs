namespace SharpMail.Store.AzureCosmosDb.Entities;

internal sealed record AttachmentChunkDocument(
    Guid AttemptId,
    int AttachmentIndex,
    int Sequence,
    string Data)
{
    public string Id => $"att-{AttachmentIndex}-{Sequence}";

    public string Kind => "attachment";
}
