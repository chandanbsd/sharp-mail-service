using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using SharpMail.Store.AzureCosmosDb.Entities;

namespace SharpMail.Store.AzureCosmosDb.Stores;

internal sealed class CosmosDbAuditStore(
    Container container) : IEmailAuditStore
{
    // A Cosmos item holds at most 2 MB, so attachment bytes live in their own items beside the attempt.
    private const int ChunkBytes = 512 * 1024;

    public async Task<bool> TryCreateAsync(EmailAttempt attempt, CancellationToken token)
    {
        if (!await CreateAsync(attempt.AttemptId, new EmailSubmissionDocument(WithoutContent(attempt)), token)) return false;
        for (var index = 0; index < attempt.Message.Attachments.Length; index++)
        {
            if (attempt.Message.Attachments[index].Content is not { } content) continue;
            for (var offset = 0; offset < content.Length; offset += ChunkBytes)
            {
                var chunk = new AttachmentChunkDocument(attempt.AttemptId, index, offset / ChunkBytes,
                    Convert.ToBase64String(content, offset, Math.Min(ChunkBytes, content.Length - offset)));
                await CreateAsync(attempt.AttemptId, chunk, token);
            }
        }

        return true;
    }

    public async Task<EmailAttempt?> FindAsync(Guid attemptId, CancellationToken token)
    {
        if ((await ReadAsync(attemptId, token))?.Attempt is not { } attempt) return null;
        if (attempt.Message.Attachments.All(a => a.Length == 0 || a.Content is not null || a.IsSensitive)) return attempt;
        var chunks = (await QueryAsync<AttachmentChunkDocument>(
            new QueryDefinition("SELECT * FROM c WHERE c.kind = 'attachment'"),
            new QueryRequestOptions { PartitionKey = Partition(attemptId) }, token))
            .OrderBy(c => c.AttachmentIndex).ThenBy(c => c.Sequence).ToArray();
        var attachments = attempt.Message.Attachments.Select((a, index) => a.Length == 0 || a.Content is not null || a.IsSensitive ? a : a with
        {
            Content = chunks.Where(c => c.AttachmentIndex == index).SelectMany(c => Convert.FromBase64String(c.Data)).ToArray()
        });
        return attempt with { Message = attempt.Message with { Attachments = [.. attachments] } };
    }

    private static EmailAttempt WithoutContent(EmailAttempt attempt) => attempt with
    {
        Message = attempt.Message with { Attachments = [.. attempt.Message.Attachments.Select(a => a with { Content = null })] }
    };

    public Task<bool> CompleteAsync(EmailAttempt completed, CancellationToken token) =>
        ReplaceAsync(completed, SubmissionStatus.Pending, token);

    public Task<bool> TryResolveAsync(EmailAttempt resolved, SubmissionStatus expected, CancellationToken token) =>
        ReplaceAsync(resolved, expected, token);

    private async Task<(EmailAttempt Attempt, string? ETag)?> ReadAsync(Guid attemptId, CancellationToken token)
    {
        using var response = await container.ReadItemStreamAsync("attempt", Partition(attemptId), cancellationToken: token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(response.Content, cancellationToken: token);
        var attempt = document.RootElement.GetProperty("attempt").Deserialize<EmailAttempt>(AuditJson.Options)!;
        return (attempt, response.Headers.ETag);
    }

    private async Task<bool> ReplaceAsync(EmailAttempt replacement, SubmissionStatus expected, CancellationToken token)
    {
        if (await ReadAsync(replacement.AttemptId, token) is not var (current, etag) || current.Status != expected || !current.SameGeneration(replacement)) return false;
        using var body = Serialize(new EmailSubmissionDocument(WithoutContent(replacement)));
        using var response = await container.ReplaceItemStreamAsync(body, "attempt", Partition(replacement.AttemptId),
            new ItemRequestOptions { IfMatchEtag = etag }, token);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<IReadOnlyList<Guid>> FindByProviderIdAsync(string transport, string messageId, CancellationToken token)
    {
        var query = new QueryDefinition("SELECT TOP 2 VALUE c.attemptId FROM c WHERE c.id = 'attempt' AND c.attempt.transport = @transport AND c.attempt.providerMessageId = @id")
            .WithParameter("@transport", transport).WithParameter("@id", messageId);
        return await QueryAsync<Guid>(query, null, token);
    }

    public Task<bool> TryAppendAsync(Guid attemptId, RecipientDeliveryEvent delivery, CancellationToken token) =>
        CreateAsync(attemptId, new RecipientDeliveryEventDocument(attemptId, delivery), token);

    public Task<IReadOnlyList<RecipientDeliveryEvent>> ReadEventsAsync(Guid attemptId, CancellationToken token) =>
        QueryAsync<RecipientDeliveryEvent>(new QueryDefinition("SELECT VALUE c.delivery FROM c WHERE IS_DEFINED(c.delivery)"),
            new QueryRequestOptions { PartitionKey = Partition(attemptId) }, token);

    public async Task<IReadOnlyList<Guid>> SearchAsync(AttemptQuery query, CancellationToken token)
    {
        var filters = new List<string> { "c.id = 'attempt'" };
        var parameters = new Dictionary<string, object>();
        if (query.CorrelationId is { } correlation) { filters.Add("c.attempt.correlationId = @correlation"); parameters["@correlation"] = correlation; }
        if (query.Status is { } status) { filters.Add("c.attempt.status = @status"); parameters["@status"] = status.ToString(); }
        if (query.CreatedFrom is { } from) { filters.Add("c.createdAtTicks >= @from"); parameters["@from"] = from.UtcTicks; }
        if (query.CreatedBefore is { } before) { filters.Add("c.createdAtTicks < @before"); parameters["@before"] = before.UtcTicks; }
        if (query.RecipientAddress is { } address) { filters.Add("ARRAY_CONTAINS(c.recipients, @address)"); parameters["@address"] = address; }
        var definition = new QueryDefinition(
            $"SELECT TOP {query.Limit} VALUE c.attemptId FROM c WHERE {string.Join(" AND ", filters)} ORDER BY c.createdAtTicks DESC");
        foreach (var (name, value) in parameters) definition = definition.WithParameter(name, value);
        return await QueryAsync<Guid>(definition, null, token);
    }

    public async Task<bool> DeleteAsync(Guid attemptId, CancellationToken token)
    {
        var items = await QueryAsync<string>(new QueryDefinition("SELECT VALUE c.id FROM c"),
            new QueryRequestOptions { PartitionKey = Partition(attemptId) }, token);
        // The attempt goes last, so a failed delete can be repeated and still finds the attempt.
        foreach (var id in items.Where(id => id != "attempt"))
            using (await container.DeleteItemStreamAsync(id, Partition(attemptId), cancellationToken: token)) { }
        using var response = await container.DeleteItemStreamAsync("attempt", Partition(attemptId), cancellationToken: token);
        if (response.StatusCode == HttpStatusCode.NotFound) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<int> PurgeAsync(DateTimeOffset createdBefore, CancellationToken token)
    {
        var ids = await QueryAsync<Guid>(new QueryDefinition("SELECT VALUE c.attemptId FROM c WHERE c.id = 'attempt' AND c.createdAtTicks < @before")
            .WithParameter("@before", createdBefore.UtcTicks), null, token);
        var removed = 0;
        foreach (var id in ids)
            if (await DeleteAsync(id, token)) removed++;
        return removed;
    }

    private async Task<IReadOnlyList<T>> QueryAsync<T>(QueryDefinition query, QueryRequestOptions? options, CancellationToken token)
    {
        var results = new List<T>();
        using var pages = container.GetItemQueryStreamIterator(query, requestOptions: options);
        while (pages.HasMoreResults)
        {
            using var response = await pages.ReadNextAsync(token);
            response.EnsureSuccessStatusCode();
            using var page = await JsonDocument.ParseAsync(response.Content, cancellationToken: token);
            foreach (var item in page.RootElement.GetProperty("Documents").EnumerateArray())
                results.Add(item.Deserialize<T>(AuditJson.Options)!);
        }
        return results;
    }

    private async Task<bool> CreateAsync<T>(Guid id, T document, CancellationToken token)
    {
        using var body = Serialize(document);
        using var response = await container.CreateItemStreamAsync(body, Partition(id), cancellationToken: token);
        if (response.StatusCode == HttpStatusCode.Conflict) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }

    private static MemoryStream Serialize<T>(T item) => new(Encoding.UTF8.GetBytes(AuditJson.Write(item)));
    private static PartitionKey Partition(Guid id) => new(id.ToString("D"));
}
