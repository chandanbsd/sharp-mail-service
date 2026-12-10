using System.Net;
using System.Text;
using Microsoft.Azure.Cosmos;
using SharpMail.Data;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Stores;

public sealed class CosmosStoreTests : AuditStoreContract
{
    protected override Task<IEmailAuditStore?> CreateStoreAsync() => StoreEnvironment.CosmosAsync();

    private static EmailAttempt LargeAttempt() => NewAttempt(message: Samples.Message() with
    {
        Content = new("receipt", null, new string('a', 3 * 1024 * 1024))
    });

    [Fact]
    public async Task An_interrupted_upload_stays_hidden_and_a_retry_finishes_it()
    {
        var store = await StoreAsync();
        var fault = new FailBatches(after: 2);
        var interrupted = StoreEnvironment.CosmosStore((await StoreEnvironment.CosmosContainerAsync(fault))!);
        var attempt = LargeAttempt();

        await Assert.ThrowsAnyAsync<Exception>(() => interrupted.TryCreateAsync(attempt, Token));

        Assert.Null(await store.FindAsync(attempt.AttemptId, Token));
        Assert.DoesNotContain(attempt.AttemptId, await store.SearchAsync(new AttemptQuery(Limit: 500), Token));
        Assert.True(await store.TryCreateAsync(attempt, Token));
        Assert.Equal(attempt.Message.Content, (await store.FindAsync(attempt.AttemptId, Token))!.Message.Content);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_interrupted_delete_stays_hidden_and_can_be_finished(bool byPurge)
    {
        var store = await StoreAsync();
        var container = (await StoreEnvironment.CosmosContainerAsync())!;
        var fault = new FailBatches(after: 0);
        var interrupted = StoreEnvironment.CosmosStore((await StoreEnvironment.CosmosContainerAsync(fault))!);
        // Far enough in the past that the purge cannot touch attempts other tests are using.
        var attempt = LargeAttempt() with { CreatedAtUtc = new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero) };
        Assert.True(await store.TryCreateAsync(attempt, Token));

        await Assert.ThrowsAnyAsync<Exception>(() => interrupted.DeleteAsync(attempt.AttemptId, Token));

        Assert.Null(await store.FindAsync(attempt.AttemptId, Token));
        var late = new RecipientDeliveryEvent(new("late", "to@example.com", DeliveryKind.Delivered, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);
        Assert.False(await store.TryAppendAsync(attempt.AttemptId, late, Token));
        Assert.True(await ItemCountAsync(container, attempt.AttemptId) > 1);
        if (byPurge) Assert.True(await store.PurgeAsync(attempt.CreatedAtUtc.AddDays(1), Token) >= 1);
        else Assert.True(await store.DeleteAsync(attempt.AttemptId, Token));
        Assert.Equal(0, await ItemCountAsync(container, attempt.AttemptId));
    }

    [Fact]
    public async Task A_missing_part_is_reported_instead_of_returning_a_shortened_message()
    {
        var store = await StoreAsync();
        var container = (await StoreEnvironment.CosmosContainerAsync())!;
        var attempt = LargeAttempt();
        await store.TryCreateAsync(attempt, Token);
        using var removed = await container.DeleteItemStreamAsync("payload-0", new(attempt.AttemptId.ToString("D")), cancellationToken: Token);
        removed.EnsureSuccessStatusCode();

        await Assert.ThrowsAsync<InvalidDataException>(() => store.FindAsync(attempt.AttemptId, Token));
    }

    [Fact]
    public async Task An_attempt_stored_by_0_1_0_still_reads_and_completes()
    {
        var store = await StoreAsync();
        var container = (await StoreEnvironment.CosmosContainerAsync())!;
        var id = Guid.NewGuid();
        var partition = new PartitionKey(id.ToString("D"));
        var content = "attached"u8.ToArray();
        var attempt = NewAttempt(message: Samples.Message() with
        {
            Attachments = [new("a.txt", "text/plain", null) { Length = content.Length }]
        }) with
        { AttemptId = id };
        // The 0.1.0 shape: no state, attachment bytes in "att-{index}-{sequence}" items.
        await CreateAsync(container, partition, new
        {
            id = "attempt",
            attemptId = id,
            attempt,
            createdAtTicks = attempt.CreatedAtUtc.UtcTicks,
            recipients = attempt.Message.RecipientAddresses().ToArray()
        });
        await CreateAsync(container, partition, new
        {
            id = "att-0-0",
            attemptId = id,
            kind = "attachment",
            attachmentIndex = 0,
            sequence = 0,
            data = Convert.ToBase64String(content)
        });

        var found = (await store.FindAsync(id, Token))!;
        Assert.Equal(content, found.Message.Attachments[0].Content);
        Assert.True(await store.CompleteAsync(found with { Status = SubmissionStatus.Accepted }, Token));
        Assert.Equal(content, (await store.FindAsync(id, Token))!.Message.Attachments[0].Content);
    }

    private static async Task CreateAsync<T>(Container container, PartitionKey partition, T item)
    {
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(AuditJson.Write(item)));
        using var response = await container.CreateItemStreamAsync(body, partition, cancellationToken: Token);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<int> ItemCountAsync(Container container, Guid id)
    {
        using var pages = container.GetItemQueryIterator<int>("SELECT VALUE COUNT(1) FROM c",
            requestOptions: new() { PartitionKey = new PartitionKey(id.ToString("D")) });
        var count = 0;
        while (pages.HasMoreResults) count += (await pages.ReadNextAsync(Token)).Sum();
        return count;
    }

    /// <summary>Lets the first transactional batches through, then fails the rest as a lost connection would.</summary>
    private sealed class FailBatches(int after) : RequestHandler
    {
        private int _batches;

        public override Task<ResponseMessage> SendAsync(RequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Headers["x-ms-cosmos-is-batch-request"] is not null && ++_batches > after)
                return Task.FromResult(new ResponseMessage(HttpStatusCode.ServiceUnavailable));
            return base.SendAsync(request, cancellationToken);
        }
    }
}
