using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Stores;

/// <summary>The behavior every audit store must share. Each store runs this same suite.</summary>
public abstract class AuditStoreContract
{
    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected abstract Task<IEmailAuditDataContext?> CreateStoreAsync();

    protected async Task<IEmailAuditDataContext> StoreAsync()
    {
        var store = await CreateStoreAsync();
        Assert.SkipWhen(store is null, "Set the store's SHARPMAIL_TEST_* variable to run this suite.");
        return store!;
    }

    protected static EmailAttempt NewAttempt(string? transport = null, EmailMessageInput? message = null) =>
        new(Guid.CreateVersion7(), "correlation", transport ?? "t-" + Guid.NewGuid().ToString("N"),
            message ?? Samples.Message(), DateTimeOffset.UtcNow);

    [Fact]
    public async Task Creating_the_same_attempt_twice_reports_a_duplicate()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        Assert.True(await store.TryCreateAsync(attempt, Token));
        Assert.False(await store.TryCreateAsync(attempt, Token));
    }

    [Fact]
    public async Task A_stored_attempt_reads_back_unchanged()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        await store.TryCreateAsync(attempt, Token);
        var found = await store.FindAsync(attempt.AttemptId, Token);
        Assert.NotNull(found);
        Assert.Equal(attempt.Message.Content, found.Message.Content);
        Assert.Equal(attempt.Message.To, found.Message.To);
        Assert.Equal(SubmissionStatus.Pending, found.Status);
    }

    [Fact]
    public async Task A_missing_attempt_is_null()
    {
        var store = await StoreAsync();
        Assert.Null(await store.FindAsync(Guid.NewGuid(), Token));
    }

    [Fact]
    public async Task Completion_is_visible_on_the_next_read()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        await store.TryCreateAsync(attempt, Token);
        await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted, ProviderMessageId = "m-1" }, Token);
        var found = await store.FindAsync(attempt.AttemptId, Token);
        Assert.Equal(SubmissionStatus.Accepted, found!.Status);
        Assert.Equal("m-1", found.ProviderMessageId);
    }

    [Fact]
    public async Task Provider_ids_resolve_within_their_transport_and_are_case_sensitive()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        await store.TryCreateAsync(attempt, Token);
        await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted, ProviderMessageId = "Msg-Abc" }, Token);
        Assert.Equal([attempt.AttemptId], await store.FindByProviderIdAsync(attempt.Transport, "Msg-Abc", Token));
        Assert.Empty(await store.FindByProviderIdAsync(attempt.Transport, "msg-abc", Token));
        Assert.Empty(await store.FindByProviderIdAsync("other-transport", "Msg-Abc", Token));
    }

    [Fact]
    public async Task Delivery_events_deduplicate_and_read_back()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        await store.TryCreateAsync(attempt, Token);
        var delivery = new RecipientDeliveryEvent(new("e1", "To", 0, DeliveryKind.Delivered, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);
        Assert.True(await store.TryAppendAsync(attempt.AttemptId, delivery, Token));
        Assert.False(await store.TryAppendAsync(attempt.AttemptId, delivery, Token));
        Assert.Single(await store.ReadEventsAsync(attempt.AttemptId, Token));
    }
}
