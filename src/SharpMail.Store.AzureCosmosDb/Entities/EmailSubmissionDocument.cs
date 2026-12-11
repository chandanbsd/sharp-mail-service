using SharpMail.Data.Entities;

namespace SharpMail.Store.AzureCosmosDb.Entities;

internal sealed record EmailSubmissionDocument(
    EmailAttempt Attempt,
    string State = "ready",
    string? PayloadHash = null,
    int PayloadLength = 0,
    int Uploaded = 0)
{
    public string Id => "attempt";
    public Guid AttemptId => Attempt.AttemptId;

    // Searchable copies of values that are awkward to query inside the attempt itself.
    public long CreatedAtTicks => Attempt.CreatedAtUtc.UtcTicks;
    public string[] Recipients => [.. Attempt.Message.RecipientAddresses()];
}
