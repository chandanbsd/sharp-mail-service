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
        var delivery = new RecipientDeliveryEvent(new("e1", "to@example.com", DeliveryKind.Delivered, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);
        Assert.True(await store.TryAppendAsync(attempt.AttemptId, delivery, Token));
        Assert.False(await store.TryAppendAsync(attempt.AttemptId, delivery, Token));
        Assert.Single(await store.ReadEventsAsync(attempt.AttemptId, Token));
    }

    [Fact]
    public async Task An_attempt_completes_only_once()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        await store.TryCreateAsync(attempt, Token);
        Assert.True(await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted, ProviderMessageId = "first" }, Token));
        Assert.False(await store.CompleteAsync(attempt with { Status = SubmissionStatus.Failed, ProviderMessageId = "second" }, Token));
        var found = await store.FindAsync(attempt.AttemptId, Token);
        Assert.Equal(SubmissionStatus.Accepted, found!.Status);
        Assert.Equal("first", found.ProviderMessageId);
        Assert.Empty(await store.FindByProviderIdAsync(attempt.Transport, "second", Token));
    }

    [Fact]
    public async Task An_unknown_attempt_can_be_resolved_once()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        await store.TryCreateAsync(attempt, Token);
        await store.CompleteAsync(attempt with { Status = SubmissionStatus.Unknown, FailureCode = "TimeoutException" }, Token);
        var resolved = attempt with { Status = SubmissionStatus.Accepted, FailureCode = "TimeoutException" } with { ResolutionReason = "seen in provider log" };
        Assert.True(await store.TryResolveAsync(resolved, SubmissionStatus.Unknown, Token));
        Assert.False(await store.TryResolveAsync(resolved with { Status = SubmissionStatus.Failed }, SubmissionStatus.Unknown, Token));
        var found = await store.FindAsync(attempt.AttemptId, Token);
        Assert.Equal(SubmissionStatus.Accepted, found!.Status);
        Assert.Equal("seen in provider log", found.ResolutionReason);
    }

    [Fact]
    public async Task A_pending_attempt_can_be_resolved_and_a_missing_one_cannot()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        await store.TryCreateAsync(attempt, Token);
        Assert.True(await store.TryResolveAsync(attempt with { Status = SubmissionStatus.Failed }, SubmissionStatus.Pending, Token));
        Assert.False(await store.TryResolveAsync(NewAttempt() with { Status = SubmissionStatus.Failed }, SubmissionStatus.Pending, Token));
        Assert.False(await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted }, Token));
    }

    [Fact]
    public async Task Concurrent_completions_have_exactly_one_winner()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt();
        await store.TryCreateAsync(attempt, Token);
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted, ProviderMessageId = "p" + i }, Token)));
        Assert.Single(results, won => won);
    }

    [Fact]
    public async Task Long_provider_ids_and_transports_up_to_the_limits_are_stored()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt(transport: new string('t', SharpMail.Data.AuditLimits.MaxTransportLength));
        await store.TryCreateAsync(attempt, Token);
        var id = new string('p', SharpMail.Data.AuditLimits.MaxProviderMessageIdLength);
        Assert.True(await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted, ProviderMessageId = id }, Token));
        Assert.Equal([attempt.AttemptId], await store.FindByProviderIdAsync(attempt.Transport, id, Token));
    }

    [Fact]
    public async Task Attachments_headers_and_their_sizes_read_back_exactly()
    {
        var store = await StoreAsync();
        var small = new byte[] { 1, 2, 3 };
        var message = Samples.Message() with
        {
            Attachments = [new("a.bin", "application/octet-stream", small), new("empty.txt", "text/plain", [])],
            Headers = [new("List-Unsubscribe", "<mailto:u@example.com>")]
        };
        var attempt = NewAttempt(message: message.Normalize());
        await store.TryCreateAsync(attempt, Token);
        var found = (await store.FindAsync(attempt.AttemptId, Token))!.Message;
        Assert.Equal(small, found.Attachments[0].Content);
        Assert.Equal(3, found.Attachments[0].Length);
        Assert.Equal(0, found.Attachments[1].Length);
        Assert.Equal("List-Unsubscribe", found.Headers.Single().Name);
    }

    [Fact]
    public async Task A_message_at_the_default_size_limit_is_held_and_survives_completion()
    {
        var store = await StoreAsync();
        var content = new byte[10 * 1024 * 1024 - 1000];
        Random.Shared.NextBytes(content);
        var message = (Samples.Message() with { Attachments = [new("big.bin", "application/octet-stream", content)] }).Normalize();
        var attempt = NewAttempt(message: message);
        Assert.True(await store.TryCreateAsync(attempt, Token));
        Assert.Equal(content, (await store.FindAsync(attempt.AttemptId, Token))!.Message.Attachments[0].Content);
        Assert.True(await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted }, Token));
        var completed = (await store.FindAsync(attempt.AttemptId, Token))!;
        Assert.Equal(SubmissionStatus.Accepted, completed.Status);
        Assert.Equal(content, completed.Message.Attachments[0].Content);
    }

    [Fact]
    public async Task A_sensitive_attachment_keeps_its_description_without_content()
    {
        var store = await StoreAsync();
        var message = (Samples.Message() with
        {
            Attachments = [new("a.pdf", "application/pdf", null, IsSensitive: true, Length: 12), new("b.bin", "application/octet-stream", [7, 8])]
        }).Normalize();
        var attempt = NewAttempt(message: message);
        await store.TryCreateAsync(attempt, Token);
        var found = (await store.FindAsync(attempt.AttemptId, Token))!.Message.Attachments;
        Assert.Null(found[0].Content);
        Assert.Equal(12, found[0].Length);
        Assert.True(found[0].IsSensitive);
        Assert.Equal([7, 8], found[1].Content);
    }

    [Fact]
    public async Task A_redacted_stored_message_never_contains_the_secret()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt(message: Samples.Message("Code [REDACTED]"));
        await store.TryCreateAsync(attempt, Token);
        await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted }, Token);
        var found = (await store.FindAsync(attempt.AttemptId, Token))!;
        Assert.Equal("Code [REDACTED]", found.Message.Content.Subject);
        Assert.Null(found.Message.Content.Redacted);
    }
}
