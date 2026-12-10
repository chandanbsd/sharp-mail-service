using System.Security.Cryptography;
using System.Text;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Store.AzureBlobStorage.Stores;

internal sealed class BlobStorageAuditStore(
    BlobContainerClient container) : IEmailAuditStore
{
    private BlobClient Snapshot(Guid id) => container.GetBlobClient($"attempts/{id:D}/snapshot");
    private BlobClient Outcome(Guid id) => container.GetBlobClient($"attempts/{id:D}/outcome");

    // Blob storage cannot query, so small index blobs stand in. Each is named for what it finds and holds nothing.
    // They are written before the snapshot: a crash leaves an index entry with no attempt, which search skips and purge removes.
    private const string DateIndex = "index/date/";

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string DateKey(EmailAttempt attempt) => $"{DateIndex}{attempt.CreatedAtUtc.UtcTicks:D19}-{attempt.AttemptId:D}";
    private static string CorrelationKey(string correlationId, Guid id) => $"index/correlation/{Hash(correlationId)}/{id:D}";
    private static string RecipientKey(string address, Guid id) => $"index/recipient/{Hash(address)}/{id:D}";

    public async Task<bool> TryCreateAsync(EmailAttempt attempt, CancellationToken token)
    {
        await CreateAsync(container.GetBlobClient(DateKey(attempt)), attempt.AttemptId, token);
        if (attempt.CorrelationId is { } correlation)
            await CreateAsync(container.GetBlobClient(CorrelationKey(correlation, attempt.AttemptId)), attempt.AttemptId, token);
        foreach (var address in attempt.Message.RecipientAddresses())
            await CreateAsync(container.GetBlobClient(RecipientKey(address, attempt.AttemptId)), attempt.AttemptId, token);
        return await CreateAsync(Snapshot(attempt.AttemptId), attempt, token);
    }

    public async Task<IReadOnlyList<Guid>> SearchAsync(AttemptQuery query, CancellationToken token)
    {
        // Start from the narrowest index, then check every filter against the attempt itself.
        var candidates = new HashSet<Guid>();
        if (query.CorrelationId is { } correlation) await CollectAsync($"index/correlation/{Hash(correlation)}/", candidates, token);
        else if (query.RecipientAddress is { } address) await CollectAsync($"index/recipient/{Hash(address)}/", candidates, token);
        else await CollectAsync(DateIndex, candidates, token, query);

        var matches = new List<EmailAttempt>();
        foreach (var id in candidates)
            if (await FindAsync(id, token) is { } attempt && query.Matches(attempt)) matches.Add(attempt);
        return [.. matches.OrderByDescending(a => a.CreatedAtUtc).ThenBy(a => a.AttemptId).Take(query.Limit).Select(a => a.AttemptId)];
    }

    private async Task CollectAsync(string prefix, HashSet<Guid> ids, CancellationToken token, AttemptQuery? range = null)
    {
        await foreach (var blob in container.GetBlobsAsync(new GetBlobsOptions { Prefix = prefix }, token))
        {
            var name = Path.GetFileName(blob.Name);
            if (range is not null)
            {
                // Date entries sort by creation time, so entries outside the range are skipped without a read.
                var ticks = long.Parse(name[..19]);
                if (range.CreatedFrom is { } from && ticks < from.UtcTicks) continue;
                if (range.CreatedBefore is { } before && ticks >= before.UtcTicks) break;
                name = name[20..];
            }

            ids.Add(Guid.Parse(name));
        }
    }

    public async Task<bool> DeleteAsync(Guid attemptId, CancellationToken token)
    {
        var attempt = await FindAsync(attemptId, token);
        if (attempt is not null)
        {
            if (attempt.ProviderMessageId is { } messageId)
                await container.GetBlobClient($"{ProviderPrefix(attempt.Transport, messageId)}{attemptId:D}").DeleteIfExistsAsync(cancellationToken: token);
            foreach (var address in attempt.Message.RecipientAddresses())
                await container.GetBlobClient(RecipientKey(address, attemptId)).DeleteIfExistsAsync(cancellationToken: token);
            if (attempt.CorrelationId is { } correlation)
                await container.GetBlobClient(CorrelationKey(correlation, attemptId)).DeleteIfExistsAsync(cancellationToken: token);
        }

        // The snapshot goes last among the attempt's own blobs and the date entry after it, so a failed delete can be repeated.
        var names = new List<string>();
        await foreach (var blob in container.GetBlobsAsync(new GetBlobsOptions { Prefix = $"attempts/{attemptId:D}/" }, token))
            names.Add(blob.Name);
        foreach (var name in names.OrderBy(n => n.EndsWith("/snapshot", StringComparison.Ordinal)))
            await container.GetBlobClient(name).DeleteIfExistsAsync(cancellationToken: token);
        if (attempt is not null) await container.GetBlobClient(DateKey(attempt)).DeleteIfExistsAsync(cancellationToken: token);
        return attempt is not null;
    }

    public async Task<int> PurgeAsync(DateTimeOffset createdBefore, CancellationToken token)
    {
        var entries = new List<string>();
        await foreach (var blob in container.GetBlobsAsync(new GetBlobsOptions { Prefix = DateIndex }, token))
        {
            var name = Path.GetFileName(blob.Name);
            if (long.Parse(name[..19]) >= createdBefore.UtcTicks) break;
            entries.Add(blob.Name);
        }

        var removed = 0;
        foreach (var entry in entries)
        {
            var id = Guid.Parse(Path.GetFileName(entry)[20..]);
            var attempt = await FindAsync(id, token);
            // An entry whose attempt is gone, or a stale one from a repeated submission, is only an index entry.
            if (attempt is null || attempt.CreatedAtUtc < createdBefore)
            {
                if (await DeleteAsync(id, token)) removed++;
            }
            await container.GetBlobClient(entry).DeleteIfExistsAsync(cancellationToken: token);
        }

        return removed;
    }

    public async Task<EmailAttempt?> FindAsync(Guid attemptId, CancellationToken token) =>
        await ReadAsync<EmailAttempt>(Outcome(attemptId), token) ?? await ReadAsync<EmailAttempt>(Snapshot(attemptId), token);

    public async Task<bool> CompleteAsync(EmailAttempt completed, CancellationToken token)
    {
        // The outcome is written first and exactly once, so a second completion cannot leave a stale provider index.
        if (!await CreateAsync(Outcome(completed.AttemptId), completed, token)) return false;
        if (completed.ProviderMessageId is { } messageId)
        {
            var index = container.GetBlobClient($"{ProviderPrefix(completed.Transport, messageId)}{completed.AttemptId:D}");
            await CreateAsync(index, completed.AttemptId, token);
        }

        return true;
    }

    public async Task<bool> TryResolveAsync(EmailAttempt resolved, SubmissionStatus expected, CancellationToken token)
    {
        var outcome = Outcome(resolved.AttemptId);
        BlobDownloadResult current;
        try
        {
            current = (await outcome.DownloadContentAsync(token)).Value;
        }
        catch (RequestFailedException e) when (e.ErrorCode == "BlobNotFound")
        {
            // Nothing has completed the attempt yet. Only a Pending attempt that exists can be resolved from here.
            if (expected != SubmissionStatus.Pending || await ReadAsync<EmailAttempt>(Snapshot(resolved.AttemptId), token) is null) return false;
            return await CreateAsync(outcome, resolved, token);
        }

        var previous = AuditJson.Read<EmailAttempt>(current.Content.ToString());
        if (previous.Status != expected || !previous.SameGeneration(resolved)) return false;
        try
        {
            await outcome.UploadAsync(BinaryData.FromString(AuditJson.Write(resolved)),
                new BlobUploadOptions { Conditions = new BlobRequestConditions { IfMatch = current.Details.ETag } }, token);
            if (resolved.ProviderMessageId is { } id)
                await CreateAsync(container.GetBlobClient($"{ProviderPrefix(resolved.Transport, id)}{resolved.AttemptId:D}"), resolved.AttemptId, token);
            return true;
        }
        catch (RequestFailedException e) when (e.Status == 412)
        {
            return false;
        }
    }

    private static string ProviderPrefix(string transport, string messageId) =>
        $"providers/{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AuditJson.Write(new[] { transport, messageId }))))}/";

    public async Task<IReadOnlyList<Guid>> FindByProviderIdAsync(string transport, string messageId, CancellationToken token)
    {
        var matches = new List<Guid>();
        await foreach (var blob in container.GetBlobsAsync(new GetBlobsOptions { Prefix = ProviderPrefix(transport, messageId) }, token))
        {
            matches.Add(Guid.Parse(Path.GetFileName(blob.Name)));
            if (matches.Count == 2) break;
        }
        return matches;
    }

    public Task<bool> TryAppendAsync(Guid attemptId, RecipientDeliveryEvent delivery, CancellationToken token) =>
        CreateAsync(container.GetBlobClient($"attempts/{attemptId:D}/events/{DeliveryIdentity.Key(delivery.Notification)}"), delivery, token);

    public async Task<IReadOnlyList<RecipientDeliveryEvent>> ReadEventsAsync(Guid attemptId, CancellationToken token)
    {
        var events = new List<RecipientDeliveryEvent>();
        await foreach (var blob in container.GetBlobsAsync(new GetBlobsOptions { Prefix = $"attempts/{attemptId:D}/events/" }, token))
        {
            var content = await container.GetBlobClient(blob.Name).DownloadContentAsync(token);
            events.Add(AuditJson.Read<RecipientDeliveryEvent>(content.Value.Content.ToString()));
        }
        return events;
    }

    private static async Task<bool> CreateAsync<T>(BlobClient blob, T item, CancellationToken token)
    {
        try
        {
            await blob.UploadAsync(BinaryData.FromString(AuditJson.Write(item)),
                new BlobUploadOptions { Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All } }, token);
            return true;
        }
        catch (RequestFailedException e) when (e.ErrorCode is "BlobAlreadyExists" or "ConditionNotMet") { return false; }
    }

    private static async Task<T?> ReadAsync<T>(BlobClient blob, CancellationToken token) where T : class
    {
        try { return AuditJson.Read<T>((await blob.DownloadContentAsync(token)).Value.Content.ToString()); }
        catch (RequestFailedException e) when (e.ErrorCode == "BlobNotFound") { return null; }
    }
}
