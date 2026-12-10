using System.Security.Cryptography;
using System.Text;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using Xunit;

namespace SharpMail.Tests.Stores;

public sealed class BlobStoreTests : AuditStoreContract
{
    protected override Task<IEmailAuditStore?> CreateStoreAsync() => StoreEnvironment.BlobAsync();

    [Fact]
    public async Task An_attempt_stored_by_0_1_0_reads_updates_and_deletes_completely()
    {
        var store = await StoreAsync();
        var correlation = "legacy-" + Guid.NewGuid().ToString("N");
        var pending = NewAttempt(correlation: correlation);
        var id = pending.AttemptId;
        var completed = pending with { Status = SubmissionStatus.Accepted, ProviderMessageId = "p-" + correlation };
        var delivered = Event("e1", DeliveryKind.Delivered);

        // The 0.1.0 layout: separate snapshot, outcome and event blobs, with small index blobs beside them.
        string[] names =
        [
            $"attempts/{id:D}/snapshot",
            $"attempts/{id:D}/outcome",
            $"attempts/{id:D}/events/{DeliveryIdentity.Key(delivered.Notification)}",
            $"index/date/{pending.CreatedAtUtc.UtcTicks:D19}-{id:D}",
            $"index/correlation/{Hash(correlation)}/{id:D}",
            .. pending.Message.RecipientAddresses().Select(address => $"index/recipient/{Hash(address)}/{id:D}"),
            $"providers/{Hash(AuditJson.Write(new[] { completed.Transport, completed.ProviderMessageId }))}/{id:D}"
        ];
        await UploadAsync(names[0], pending);
        await UploadAsync(names[1], completed);
        await UploadAsync(names[2], delivered);
        foreach (var index in names[3..]) await UploadAsync(index, id);

        Assert.Equal(SubmissionStatus.Accepted, (await store.FindAsync(id, Token))!.Status);
        Assert.Equal([id], await store.FindByProviderIdAsync(completed.Transport, completed.ProviderMessageId!, Token));
        Assert.Equal([id], await store.SearchAsync(new AttemptQuery(correlation).Normalize(), Token));
        Assert.Single(await store.ReadEventsAsync(id, Token));

        Assert.True(await store.TryAppendAsync(id, Event("e2", DeliveryKind.Opened), Token));
        Assert.False(await store.TryAppendAsync(id, delivered, Token));
        Assert.Equal(2, (await store.ReadEventsAsync(id, Token)).Count);
        Assert.Equal([id], await store.FindByProviderIdAsync(completed.Transport, completed.ProviderMessageId!, Token));

        Assert.True(await store.DeleteAsync(id, Token));
        foreach (var name in names)
            Assert.False(await StoreEnvironment.BlobContainer!.GetBlobClient(name).ExistsAsync(Token), $"{name} was left behind.");
    }

    private static RecipientDeliveryEvent Event(string eventId, DeliveryKind kind) =>
        new(new(eventId, "to@example.com", kind, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static Task UploadAsync<T>(string name, T item) =>
        StoreEnvironment.BlobContainer!.GetBlobClient(name).UploadAsync(BinaryData.FromString(AuditJson.Write(item)), Token);
}
