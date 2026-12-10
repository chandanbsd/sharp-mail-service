using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Store.AzureBlobStorage.Stores;

internal sealed class BlobStorageAuditStore(BlobContainerClient container) : IEmailAuditStore
{
    // A conditional upload commits content, events and searchable metadata together.
    // The first JSON line is a range-readable summary. Legacy snapshots are upgraded on mutation.
    private sealed record Record(EmailAttempt Attempt, IReadOnlyList<RecipientDeliveryEvent> Events);
    private sealed record Version(Record Record, ETag ETag, bool LegacyKeys, bool LegacyFormat);
    private BlobClient Snapshot(Guid id) => container.GetBlobClient($"attempts/{id:D}/snapshot");

    public Task<bool> TryCreateAsync(EmailAttempt attempt, CancellationToken token) =>
        WriteAsync(new(attempt, []), null, token);

    public async Task<EmailAttempt?> FindAsync(Guid attemptId, CancellationToken token) =>
        (await ReadAsync(attemptId, token))?.Record.Attempt;

    public Task<bool> CompleteAsync(EmailAttempt completed, CancellationToken token) =>
        TryResolveAsync(completed, SubmissionStatus.Pending, token);

    public Task<bool> TryResolveAsync(EmailAttempt resolved, SubmissionStatus expected, CancellationToken token) =>
        UpdateAsync(resolved.AttemptId, current => current.Attempt.Status == expected && current.Attempt.SameGeneration(resolved)
            ? current with { Attempt = resolved } : null, token);

    public Task<bool> TryAppendAsync(Guid attemptId, RecipientDeliveryEvent delivery, CancellationToken token)
    {
        var key = DeliveryIdentity.Key(delivery.Notification);
        return UpdateAsync(attemptId, current => current.Events.Any(e => DeliveryIdentity.Key(e.Notification) == key)
            ? null : current with { Events = [.. current.Events, delivery] }, token);
    }

    public async Task<IReadOnlyList<RecipientDeliveryEvent>> ReadEventsAsync(Guid attemptId, CancellationToken token) =>
        (await ReadAsync(attemptId, token))?.Record.Events ?? [];

    private async Task<bool> UpdateAsync(Guid id, Func<Record, Record?> update, CancellationToken token)
    {
        EmailAttempt? original = null;
        while (await ReadAsync(id, token) is { } current)
        {
            original ??= current.Record.Attempt;
            current.Record.Attempt.EnsureSupported();
            if (!original.SameGeneration(current.Record.Attempt) || update(current.Record) is not { } next) return false;
            if (await WriteAsync(next, current, token)) return true;
        }
        return false;
    }

    private async Task<bool> WriteAsync(Record record, Version? current, CancellationToken token)
    {
        var attempt = record.Attempt;
        var summary = JsonSerializer.SerializeToUtf8Bytes(AttemptSummary.From(attempt), AuditJson.Options);
        using var data = new MemoryStream();
        data.Write(summary);
        data.WriteByte((byte)'\n');
        JsonSerializer.Serialize(data, record, AuditJson.Options);
        data.Position = 0;
        var metadata = new Dictionary<string, string>
        {
            ["summarybytes"] = summary.Length.ToString(CultureInfo.InvariantCulture),
            ["created"] = attempt.CreatedAtUtc.UtcTicks.ToString(CultureInfo.InvariantCulture),
            ["status"] = attempt.Status.ToString()
        };
        if (attempt.CorrelationId is { } correlation) metadata["correlation"] = Hash(correlation);
        if (attempt.ProviderMessageId is { } provider) metadata["provider"] = ProviderHash(attempt.Transport, provider);
        if (current?.LegacyKeys == true) metadata["legacykeys"] = "1";
        try
        {
            await Snapshot(attempt.AttemptId).UploadAsync(data, new BlobUploadOptions
            {
                Metadata = metadata,
                Conditions = current is null ? new() { IfNoneMatch = ETag.All } : new() { IfMatch = current.ETag }
            }, token);
            return true;
        }
        catch (RequestFailedException e) when (Race(e)) { return false; }
    }

    private async Task<Version?> ReadAsync(Guid id, CancellationToken token)
    {
        try
        {
            var blob = (await Snapshot(id).DownloadContentAsync(token)).Value;
            if (blob.Details.Metadata.TryGetValue("summarybytes", out var length))
            {
                var body = blob.Content.ToMemory()[(int.Parse(length, CultureInfo.InvariantCulture) + 1)..];
                return new(JsonSerializer.Deserialize<Record>(body.Span, AuditJson.Options)!, blob.Details.ETag,
                    blob.Details.Metadata.ContainsKey("legacykeys"), false);
            }

            var attempt = AuditJson.Read<EmailAttempt>(blob.Content.ToString());
            var prefix = $"attempts/{id:D}/";
            var events = new List<RecipientDeliveryEvent>();
            await foreach (var part in container.GetBlobsAsync(new GetBlobsOptions { Prefix = prefix }, token))
            {
                if (part.Name.EndsWith("/snapshot", StringComparison.Ordinal)) continue;
                var content = (await container.GetBlobClient(part.Name).DownloadContentAsync(token)).Value.Content.ToString();
                if (part.Name == prefix + "outcome") attempt = AuditJson.Read<EmailAttempt>(content);
                else if (part.Name.StartsWith(prefix + "events/", StringComparison.Ordinal))
                    events.Add(AuditJson.Read<RecipientDeliveryEvent>(content));
            }
            return new(new(attempt, events), blob.Details.ETag, true, true);
        }
        catch (RequestFailedException e) when (e.ErrorCode == "BlobNotFound") { return null; }
    }

    private async IAsyncEnumerable<(Guid Id, BlobItem Blob)> Snapshots([EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var blob in container.GetBlobsAsync(new GetBlobsOptions { Prefix = "attempts/", Traits = BlobTraits.Metadata }, token))
        {
            var parts = blob.Name.Split('/');
            if (parts.Length == 3 && parts[2] == "snapshot" && Guid.TryParse(parts[1], out var id)) yield return (id, blob);
        }
    }

    private async Task<AttemptSummary?> SummaryAsync(Guid id, BlobItem item, CancellationToken token)
    {
        if (!item.Metadata.TryGetValue("summarybytes", out var length))
            return await FindAsync(id, token) is { } legacy ? AttemptSummary.From(legacy) : null;
        try
        {
            var options = new BlobDownloadOptions
            {
                Range = new HttpRange(0, int.Parse(length, CultureInfo.InvariantCulture)),
                Conditions = new BlobRequestConditions { IfMatch = item.Properties.ETag }
            };
            var data = (await Snapshot(id).DownloadContentAsync(options, token)).Value.Content;
            return data.ToObjectFromJson<AttemptSummary>(AuditJson.Options);
        }
        catch (RequestFailedException e) when (Race(e))
        {
            return await FindAsync(id, token) is { } latest ? AttemptSummary.From(latest) : null;
        }
    }

    public async Task<IReadOnlyList<Guid>> FindByProviderIdAsync(string transport, string messageId, CancellationToken token)
    {
        var hash = ProviderHash(transport, messageId);
        var ids = new List<Guid>(2);
        await foreach (var (id, blob) in Snapshots(token))
        {
            if (blob.Metadata.ContainsKey("summarybytes"))
            {
                if (blob.Metadata.TryGetValue("provider", out var provider) && provider == hash) ids.Add(id);
            }
            else if (await FindAsync(id, token) is { } legacy && legacy.Transport == transport && legacy.ProviderMessageId == messageId) ids.Add(id);
            if (ids.Count == 2) break;
        }
        return ids;
    }

    public async Task<IReadOnlyList<Guid>> SearchAsync(AttemptQuery query, CancellationToken token) =>
        [.. (await SearchSummariesAsync(query, token)).Select(s => s.AttemptId)];

    public async Task<IReadOnlyList<AttemptSummary>> SearchSummariesAsync(AttemptQuery query, CancellationToken token)
    {
        var matches = new SortedSet<AttemptSummary>(Comparer<AttemptSummary>.Create((a, b) =>
        {
            var date = b.CreatedAtUtc.CompareTo(a.CreatedAtUtc);
            return date != 0 ? date : a.AttemptId.CompareTo(b.AttemptId);
        }));
        var correlation = query.CorrelationId is null ? null : Hash(query.CorrelationId);
        await foreach (var (id, blob) in Snapshots(token))
        {
            if (blob.Metadata.TryGetValue("created", out var created))
            {
                var ticks = long.Parse(created, CultureInfo.InvariantCulture);
                if (ticks < query.CreatedFrom?.UtcTicks || ticks >= query.CreatedBefore?.UtcTicks ||
                    ticks > query.After?.CreatedAtUtc.UtcTicks ||
                    (query.Status is { } status && blob.Metadata["status"] != status.ToString()) ||
                    (correlation is not null && (!blob.Metadata.TryGetValue("correlation", out var key) || key != correlation))) continue;
            }
            if (await SummaryAsync(id, blob, token) is not { } s ||
                (query.CorrelationId is not null && s.CorrelationId != query.CorrelationId) ||
                (query.Status is not null && s.Status != query.Status) ||
                s.CreatedAtUtc < query.CreatedFrom || s.CreatedAtUtc >= query.CreatedBefore ||
                (query.After is { } after && (s.CreatedAtUtc > after.CreatedAtUtc ||
                    (s.CreatedAtUtc == after.CreatedAtUtc && s.AttemptId.CompareTo(after.AttemptId) <= 0))) ||
                (query.RecipientAddress is not null && !s.Recipients.Contains(query.RecipientAddress))) continue;
            matches.Add(s);
            if (matches.Count > query.Limit) matches.Remove(matches.Max!);
        }
        return [.. matches];
    }

    public Task<bool> DeleteAsync(Guid attemptId, CancellationToken token) => DeleteAsync(attemptId, null, token);

    private async Task<bool> DeleteAsync(Guid id, DateTimeOffset? before, CancellationToken token)
    {
        EmailAttempt? original = null;
        while (await ReadAsync(id, token) is { } current)
        {
            original ??= current.Record.Attempt;
            if (!original.SameGeneration(current.Record.Attempt) || original.CreatedAtUtc >= before) return false;
            if (current.LegacyFormat)
            {
                current.Record.Attempt.EnsureSupported();
                await WriteAsync(current.Record, current, token);
                continue;
            }
            if (current.LegacyKeys) await RemoveLegacyKeysAsync(id, token);
            try
            {
                return (await Snapshot(id).DeleteIfExistsAsync(conditions: new() { IfMatch = current.ETag }, cancellationToken: token)).Value;
            }
            catch (RequestFailedException e) when (e.Status == 412) { }
        }
        return false;
    }

    private async Task RemoveLegacyKeysAsync(Guid id, CancellationToken token)
    {
        foreach (var prefix in new[] { $"attempts/{id:D}/", "index/", "providers/" })
        {
            await foreach (var blob in container.GetBlobsAsync(new GetBlobsOptions { Prefix = prefix }, token))
            {
                if (blob.Name == Snapshot(id).Name) continue;
                if (prefix.StartsWith("attempts/", StringComparison.Ordinal) || blob.Name.EndsWith(id.ToString("D"), StringComparison.Ordinal))
                    await container.GetBlobClient(blob.Name).DeleteIfExistsAsync(cancellationToken: token);
            }
        }
    }

    public async Task<int> PurgeAsync(DateTimeOffset createdBefore, CancellationToken token)
    {
        var removed = 0;
        await foreach (var (id, blob) in Snapshots(token))
        {
            if (blob.Metadata.TryGetValue("created", out var date) && long.Parse(date, CultureInfo.InvariantCulture) >= createdBefore.UtcTicks) continue;
            if (await DeleteAsync(id, createdBefore, token)) removed++;
        }
        return removed;
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string ProviderHash(string transport, string id) => Hash(AuditJson.Write(new[] { transport, id }));
    private static bool Race(RequestFailedException e) => e.Status == 412 || e.ErrorCode is "BlobAlreadyExists" or "BlobNotFound";
}
