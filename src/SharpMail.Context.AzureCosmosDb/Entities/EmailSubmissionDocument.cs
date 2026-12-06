using SharpMail.Data.Entities;

namespace SharpMail.Context.AzureCosmosDb.Entities;

internal sealed record EmailSubmissionDocument(
    EmailAttempt Attempt)
{
    public string Id => "attempt";
    public Guid AttemptId => Attempt.AttemptId;

    // Searchable copies of values that are awkward to query inside the attempt itself.
    public long CreatedAtTicks => Attempt.CreatedAtUtc.UtcTicks;
    public string[] Recipients => [.. Attempt.Message.RecipientAddresses()];
}
