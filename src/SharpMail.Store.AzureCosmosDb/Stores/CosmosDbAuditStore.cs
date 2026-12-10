using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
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
    // A Cosmos item holds at most 2 MB. A larger message is uploaded in parts behind a "staging" attempt item,
    // which becomes "ready" only after every part is stored. Every later write to the partition goes through
    // that item's ETag, so a "deleting" attempt cannot gain new parts or events.
    private const int ChunkBytes = 512 * 1024;

    private sealed record Version(EmailSubmissionDocument Document, string ETag);

    public async Task<bool> TryCreateAsync(EmailAttempt attempt, CancellationToken token)
    {
        var document = new EmailSubmissionDocument(attempt);
        if (JsonSerializer.SerializeToUtf8Bytes(document, AuditJson.Options).Length <= ChunkBytes)
            return await CreateAsync(attempt.AttemptId, document, token);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(attempt.Message, AuditJson.Options);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        // Keep only searchable metadata in the manifest. The message, including all attachments,
        // is immutable and its digest and byte count are checked before exposing it.
        var summary = attempt.Message with
        {
            Sender = new(""),
            ReplyTo = null,
            To = [.. attempt.Message.RecipientAddresses().Select(a => new MailboxInput(a))],
            Cc = [],
            Bcc = [],
            Headers = [],
            Attachments = [],
            Content = new(attempt.Message.Content.Subject[..Math.Min(attempt.Message.Content.Subject.Length, 4096)], null, null)
        };
        var staging = new EmailSubmissionDocument(attempt with { Message = summary }, "staging", hash, bytes.Length);
        await CreateAsync(attempt.AttemptId, staging, token);
        while (await ReadAsync(attempt.AttemptId, token) is { } current)
        {
            var manifest = current.Document;
            if (manifest.State != "staging") return false;
            if (manifest.PayloadHash != hash || manifest.Attempt.MessageFingerprint != attempt.MessageFingerprint)
                throw new InvalidOperationException("An incomplete attempt already holds different content.");
            var offset = manifest.Uploaded;
            if (offset == bytes.Length)
            {
                // The caller that publishes the manifest is the sole owner of the send.
                if (await ReplaceDocumentAsync(current, staging with { State = "ready", Uploaded = offset }, token)) return true;
                continue;
            }
            var count = Math.Min(ChunkBytes, bytes.Length - offset);
            using var chunk = Serialize(new { id = $"payload-{offset}", attemptId = attempt.AttemptId, data = Convert.ToBase64String(bytes, offset, count) });
            using var header = Serialize(manifest with { Uploaded = offset + count });
            var batch = GuardedBatch(current, header).CreateItemStream(chunk);
            using var result = await batch.ExecuteAsync(token);
            if (result.StatusCode == HttpStatusCode.PreconditionFailed) continue;
            EnsureSuccess(result);
        }

        throw new InvalidOperationException("The attempt was deleted during creation.");
    }

    public async Task<EmailAttempt?> FindAsync(Guid attemptId, CancellationToken token)
    {
        if (await ReadAsync(attemptId, token) is not { Document: { State: "ready" } doc }) return null;
        var attempt = doc.Attempt;
        if (doc.PayloadHash is not null)
        {
            using var bytes = new MemoryStream(doc.PayloadLength);
            for (var offset = 0; offset < doc.PayloadLength; offset += ChunkBytes)
            {
                using var response = await container.ReadItemStreamAsync($"payload-{offset}", Partition(attemptId), cancellationToken: token);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    // A delete that started after the first read is not corruption.
                    if (await ReadAsync(attemptId, token) is not { Document.State: "ready" }) return null;
                    throw new InvalidDataException("Stored Cosmos message is incomplete.");
                }
                response.EnsureSuccessStatusCode();
                using var part = await JsonDocument.ParseAsync(response.Content, cancellationToken: token);
                bytes.Write(part.RootElement.GetProperty("data").GetBytesFromBase64());
            }
            var payload = bytes.GetBuffer().AsSpan(0, (int)bytes.Length);
            if (bytes.Length != doc.PayloadLength || Convert.ToHexString(SHA256.HashData(payload)) != doc.PayloadHash)
                throw new InvalidDataException("Stored Cosmos message failed integrity verification.");
            return attempt with { Message = JsonSerializer.Deserialize<EmailMessageInput>(payload, AuditJson.Options)! };
        }

        // Rows created before snapshot manifests kept attachments in separate items.
        if (!attempt.Message.Attachments.Any(a => a.Content is null && !a.IsSensitive)) return attempt;
        var chunks = await QueryAsync<AttachmentChunkDocument>(new("SELECT * FROM c WHERE c.kind = 'attachment'"),
            new QueryRequestOptions { PartitionKey = Partition(attemptId) }, token);
        var attachments = attempt.Message.Attachments.Select((attachment, index) =>
        {
            if (attachment.Content is not null || attachment.IsSensitive) return attachment;
            var parts = chunks.Where(c => c.AttachmentIndex == index).OrderBy(c => c.Sequence).ToArray();
            var data = parts.SelectMany(c => Convert.FromBase64String(c.Data)).ToArray();
            if (data.LongLength != attachment.Length || parts.Where((p, n) => p.Sequence != n).Any())
                throw new InvalidDataException("Stored Cosmos attachment is incomplete.");
            return attachment with { Content = data };
        });
        return attempt with { Message = attempt.Message with { Attachments = [.. attachments] } };
    }

    public Task<bool> CompleteAsync(EmailAttempt completed, CancellationToken token) =>
        TryResolveAsync(completed, SubmissionStatus.Pending, token);

    public async Task<bool> TryResolveAsync(EmailAttempt replacement, SubmissionStatus expected, CancellationToken token)
    {
        while (await ReadAsync(replacement.AttemptId, token) is { } current)
        {
            var doc = current.Document;
            if (doc.State != "ready" || doc.Attempt.Status != expected || !doc.Attempt.SameGeneration(replacement)) return false;
            doc.Attempt.EnsureSupported();
            if (await ReplaceDocumentAsync(current, doc with { Attempt = replacement with { Message = doc.Attempt.Message } }, token)) return true;
        }
        return false;
    }

    private async Task<Version?> ReadAsync(Guid id, CancellationToken token)
    {
        using var response = await container.ReadItemStreamAsync("attempt", Partition(id), cancellationToken: token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var doc = await JsonSerializer.DeserializeAsync<EmailSubmissionDocument>(response.Content, AuditJson.Options, token);
        return new(doc!, response.Headers.ETag);
    }

    private async Task<bool> ReplaceDocumentAsync(Version current, EmailSubmissionDocument next, CancellationToken token)
    {
        using var body = Serialize(next);
        using var response = await container.ReplaceItemStreamAsync(body, "attempt", Partition(next.AttemptId),
            new ItemRequestOptions { IfMatchEtag = current.ETag }, token);
        if (response.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.NotFound) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }

    private TransactionalBatch GuardedBatch(Version current, Stream header) =>
        container.CreateTransactionalBatch(Partition(current.Document.AttemptId))
            .ReplaceItemStream("attempt", header, new TransactionalBatchItemRequestOptions { IfMatchEtag = current.ETag });

    private static void EnsureSuccess(TransactionalBatchResponse result)
    {
        if (!result.IsSuccessStatusCode)
            throw new CosmosException("Audit batch could not be committed.", result.StatusCode, 0, result.ActivityId, result.RequestCharge);
    }

    public async Task<IReadOnlyList<Guid>> FindByProviderIdAsync(string transport, string messageId, CancellationToken token)
    {
        var query = new QueryDefinition("SELECT TOP 2 VALUE c.attemptId FROM c WHERE c.id = 'attempt' AND (NOT IS_DEFINED(c.state) OR c.state = 'ready') AND c.attempt.transport = @transport AND c.attempt.providerMessageId = @id")
            .WithParameter("@transport", transport).WithParameter("@id", messageId);
        return await QueryAsync<Guid>(query, null, token);
    }

    public async Task<bool> TryAppendAsync(Guid attemptId, RecipientDeliveryEvent delivery, CancellationToken token)
    {
        EmailAttempt? original = null;
        while (await ReadAsync(attemptId, token) is { } current)
        {
            original ??= current.Document.Attempt;
            if (current.Document.State != "ready" || !current.Document.Attempt.SameGeneration(original)) return false;
            using var header = Serialize(current.Document);
            using var item = Serialize(new RecipientDeliveryEventDocument(attemptId, delivery));
            using var result = await GuardedBatch(current, header).CreateItemStream(item).ExecuteAsync(token);
            if (result.StatusCode == HttpStatusCode.PreconditionFailed) continue;
            if (result.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound) return false;
            EnsureSuccess(result);
            return true;
        }
        return false;
    }

    public Task<IReadOnlyList<RecipientDeliveryEvent>> ReadEventsAsync(Guid attemptId, CancellationToken token) =>
        QueryAsync<RecipientDeliveryEvent>(new QueryDefinition("SELECT VALUE c.delivery FROM c WHERE IS_DEFINED(c.delivery)"),
            new QueryRequestOptions { PartitionKey = Partition(attemptId) }, token);

    public async Task<IReadOnlyList<Guid>> SearchAsync(AttemptQuery query, CancellationToken token) =>
        [.. (await SearchSummariesAsync(query, token)).Select(s => s.AttemptId)];

    // Only the values a summary shows, so a search never downloads bodies or attachments.
    private const string SummaryProjection = """
        {"attemptId": c.attemptId, "correlationId": c.attempt.correlationId, "transport": c.attempt.transport,
         "status": c.attempt.status, "createdAtUtc": c.attempt.createdAtUtc, "completedAtUtc": c.attempt.completedAtUtc,
         "providerMessageId": c.attempt.providerMessageId, "subject": c.attempt.message.content.subject, "recipients": c.recipients}
        """;

    public async Task<IReadOnlyList<AttemptSummary>> SearchSummariesAsync(AttemptQuery query, CancellationToken token)
    {
        var filters = new List<string> { "c.id = 'attempt'", "(NOT IS_DEFINED(c.state) OR c.state = 'ready')" };
        var parameters = new Dictionary<string, object>();
        if (query.CorrelationId is { } correlation) { filters.Add("c.attempt.correlationId = @correlation"); parameters["@correlation"] = correlation; }
        if (query.Status is { } status) { filters.Add("c.attempt.status = @status"); parameters["@status"] = status.ToString(); }
        if (query.CreatedFrom is { } from) { filters.Add("c.createdAtTicks >= @from"); parameters["@from"] = from.UtcTicks; }
        if (query.CreatedBefore is { } before) { filters.Add("c.createdAtTicks < @before"); parameters["@before"] = before.UtcTicks; }
        if (query.RecipientAddress is { } address) { filters.Add("ARRAY_CONTAINS(c.recipients, @address)"); parameters["@address"] = address; }
        if (query.After is { } after)
        {
            filters.Add("(c.createdAtTicks < @afterTicks OR (c.createdAtTicks = @afterTicks AND c.attemptId > @afterId))");
            parameters["@afterTicks"] = after.CreatedAtUtc.UtcTicks;
            parameters["@afterId"] = after.AttemptId.ToString("D");
        }

        var where = string.Join(" AND ", filters);
        var page = await SummariesAsync($"SELECT TOP {query.Limit} VALUE {SummaryProjection} FROM c WHERE {where} ORDER BY c.createdAtTicks DESC", parameters);
        if (page.Count == query.Limit)
        {
            // Ordering by time and ID together needs a composite index. Without one, which attempts of the oldest
            // instant made the cut is arbitrary, so read all of that instant and order it by ID here.
            var boundary = page[^1].CreatedAtUtc.UtcTicks;
            parameters["@boundary"] = boundary;
            var tied = await SummariesAsync($"SELECT VALUE {SummaryProjection} FROM c WHERE {where} AND c.createdAtTicks = @boundary", parameters);
            page = [.. page.Where(s => s.CreatedAtUtc.UtcTicks > boundary), .. tied];
        }

        return [.. page.OrderByDescending(s => s.CreatedAtUtc)
            .ThenBy(s => s.AttemptId.ToString("D"), StringComparer.Ordinal).Take(query.Limit)];

        Task<IReadOnlyList<AttemptSummary>> SummariesAsync(string text, Dictionary<string, object> values)
        {
            var definition = new QueryDefinition(text);
            foreach (var (name, value) in values) definition = definition.WithParameter(name, value);
            return QueryAsync<AttemptSummary>(definition, null, token);
        }
    }

    public Task<bool> DeleteAsync(Guid attemptId, CancellationToken token) => DeleteAsync(attemptId, null, token);

    private async Task<bool> DeleteAsync(Guid id, DateTimeOffset? cutoff, CancellationToken token)
    {
        var options = new QueryRequestOptions { PartitionKey = Partition(id) };
        EmailAttempt? original = null;
        while (await ReadAsync(id, token) is { } current)
        {
            var doc = current.Document;
            original ??= doc.Attempt;
            if (!original.SameGeneration(doc.Attempt) || doc.Attempt.CreatedAtUtc >= cutoff) return false;
            if (doc.State != "deleting")
            {
                doc.Attempt.EnsureSupported();
                await ReplaceDocumentAsync(current, doc with { State = "deleting" }, token);
                continue;
            }
            var children = await QueryAsync<string>(new("SELECT TOP 50 VALUE c.id FROM c WHERE c.id != 'attempt'"), options, token);
            if (children.Count == 0)
            {
                using var response = await container.DeleteItemStreamAsync("attempt", Partition(id), new ItemRequestOptions { IfMatchEtag = current.ETag }, token);
                if (response.StatusCode == HttpStatusCode.PreconditionFailed) continue;
                if (response.StatusCode == HttpStatusCode.NotFound) return false;
                response.EnsureSuccessStatusCode();
                return true;
            }
            using var header = Serialize(doc);
            var batch = GuardedBatch(current, header);
            foreach (var child in children) batch.DeleteItem(child);
            using var result = await batch.ExecuteAsync(token);
            if (result.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.NotFound) continue;
            EnsureSuccess(result);
        }
        return false;
    }

    public async Task<int> PurgeAsync(DateTimeOffset createdBefore, CancellationToken token)
    {
        var query = new QueryDefinition("SELECT VALUE c.attemptId FROM c WHERE c.id = 'attempt' AND c.createdAtTicks < @before")
            .WithParameter("@before", createdBefore.UtcTicks);
        var removed = 0;
        await foreach (var id in StreamAsync<Guid>(query, new QueryRequestOptions { MaxItemCount = 100 }, token))
            if (await DeleteAsync(id, createdBefore, token)) removed++;
        return removed;
    }

    private async Task<IReadOnlyList<T>> QueryAsync<T>(QueryDefinition query, QueryRequestOptions? options, CancellationToken token)
    {
        var results = new List<T>();
        await foreach (var item in StreamAsync<T>(query, options, token)) results.Add(item);
        return results;
    }

    private async IAsyncEnumerable<T> StreamAsync<T>(QueryDefinition query, QueryRequestOptions? options,
        [EnumeratorCancellation] CancellationToken token)
    {
        using var pages = container.GetItemQueryStreamIterator(query, requestOptions: options);
        while (pages.HasMoreResults)
        {
            using var response = await pages.ReadNextAsync(token);
            response.EnsureSuccessStatusCode();
            using var page = await JsonDocument.ParseAsync(response.Content, cancellationToken: token);
            foreach (var item in page.RootElement.GetProperty("Documents").EnumerateArray())
                yield return item.Deserialize<T>(AuditJson.Options)!;
        }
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
