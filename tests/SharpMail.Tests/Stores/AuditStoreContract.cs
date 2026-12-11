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

    protected abstract Task<IEmailAuditStore?> CreateStoreAsync();

    protected async Task<IEmailAuditStore> StoreAsync()
    {
        var store = await CreateStoreAsync();
        Assert.SkipWhen(store is null, "Set the store's SHARPMAIL_TEST_* variable to run this suite.");
        return store!;
    }

    protected static EmailAttempt NewAttempt(
        string? transport = null,
        EmailMessageInput? message = null,
        string? correlation = "correlation",
        DateTimeOffset? createdAt = null) =>
        new(Guid.CreateVersion7(), correlation, transport ?? "t-" + Guid.NewGuid().ToString("N"),
            message ?? Samples.Message(), createdAt ?? DateTimeOffset.UtcNow);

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

    private static string Unique() => Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Search_finds_attempts_by_correlation_id_exactly_and_newest_first()
    {
        var store = await StoreAsync();
        var key = "corr-" + Unique();
        var older = NewAttempt(correlation: key, createdAt: DateTimeOffset.UtcNow.AddMinutes(-5));
        var newer = NewAttempt(correlation: key);
        var other = NewAttempt(correlation: key.ToUpperInvariant());
        foreach (var attempt in new[] { older, newer, other }) await store.TryCreateAsync(attempt, Token);
        Assert.Equal([newer.AttemptId, older.AttemptId], await store.SearchAsync(new AttemptQuery(CorrelationId: key).Normalize(), Token));
    }

    [Fact]
    public async Task Search_finds_attempts_by_any_recipient_ignoring_case()
    {
        var store = await StoreAsync();
        var address = $"{Unique()}@example.com";
        var toRecipient = NewAttempt(message: Samples.Message(to: address));
        var ccRecipient = NewAttempt(message: Samples.Message() with { Cc = [new(address.ToUpperInvariant())] });
        var unrelated = NewAttempt();
        foreach (var attempt in new[] { toRecipient, ccRecipient, unrelated }) await store.TryCreateAsync(attempt, Token);
        var found = await store.SearchAsync(new AttemptQuery(RecipientAddress: address.ToUpperInvariant()).Normalize(), Token);
        Assert.Equal(2, found.Count);
        Assert.Contains(toRecipient.AttemptId, found);
        Assert.Contains(ccRecipient.AttemptId, found);
    }

    [Fact]
    public async Task Search_filters_by_status_and_date_to_list_stale_attempts()
    {
        var store = await StoreAsync();
        var key = "stale-" + Unique();
        var old = DateTimeOffset.UtcNow.AddDays(-3);
        var stalePending = NewAttempt(correlation: key, createdAt: old);
        var staleUnknown = NewAttempt(correlation: key, createdAt: old.AddMinutes(1));
        var done = NewAttempt(correlation: key, createdAt: old.AddMinutes(2));
        var fresh = NewAttempt(correlation: key);
        foreach (var attempt in new[] { stalePending, staleUnknown, done, fresh }) await store.TryCreateAsync(attempt, Token);
        await store.CompleteAsync(staleUnknown with { Status = SubmissionStatus.Unknown }, Token);
        await store.CompleteAsync(done with { Status = SubmissionStatus.Accepted }, Token);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-1);

        var pending = await store.SearchAsync(new AttemptQuery(key, Status: SubmissionStatus.Pending, CreatedBefore: cutoff).Normalize(), Token);
        var unknown = await store.SearchAsync(new AttemptQuery(key, Status: SubmissionStatus.Unknown, CreatedBefore: cutoff).Normalize(), Token);
        var window = await store.SearchAsync(new AttemptQuery(key, CreatedFrom: old.AddSeconds(30), CreatedBefore: old.AddMinutes(3)).Normalize(), Token);
        Assert.Equal([stalePending.AttemptId], pending);
        Assert.Equal([staleUnknown.AttemptId], unknown);
        Assert.Equal([done.AttemptId, staleUnknown.AttemptId], window);
    }

    [Fact]
    public async Task Search_stops_at_the_limit()
    {
        var store = await StoreAsync();
        var key = "limit-" + Unique();
        for (var i = 0; i < 4; i++) await store.TryCreateAsync(NewAttempt(correlation: key), Token);
        Assert.Equal(3, (await store.SearchAsync(new AttemptQuery(key, Limit: 3).Normalize(), Token)).Count);
    }

    [Fact]
    public async Task Deleting_an_attempt_removes_it_and_everything_stored_for_it()
    {
        var store = await StoreAsync();
        var key = "delete-" + Unique();
        var message = (Samples.Message() with { Attachments = [new("a.bin", "application/octet-stream", [1, 2, 3])] }).Normalize();
        var attempt = NewAttempt(message: message, correlation: key);
        await store.TryCreateAsync(attempt, Token);
        await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted, ProviderMessageId = "del-" + key }, Token);
        await store.TryAppendAsync(attempt.AttemptId,
            new(new("e1", "to@example.com", DeliveryKind.Delivered, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow), Token);

        Assert.True(await store.DeleteAsync(attempt.AttemptId, Token));
        Assert.Null(await store.FindAsync(attempt.AttemptId, Token));
        Assert.Empty(await store.ReadEventsAsync(attempt.AttemptId, Token));
        Assert.Empty(await store.FindByProviderIdAsync(attempt.Transport, "del-" + key, Token));
        Assert.Empty(await store.SearchAsync(new AttemptQuery(CorrelationId: key).Normalize(), Token));
        Assert.False(await store.DeleteAsync(attempt.AttemptId, Token));
    }

    [Fact]
    public async Task Deleting_one_attempt_leaves_the_others()
    {
        var store = await StoreAsync();
        var key = "keep-" + Unique();
        var gone = NewAttempt(correlation: key);
        var kept = NewAttempt(correlation: key);
        await store.TryCreateAsync(gone, Token);
        await store.TryCreateAsync(kept, Token);
        await store.DeleteAsync(gone.AttemptId, Token);
        Assert.Equal([kept.AttemptId], await store.SearchAsync(new AttemptQuery(CorrelationId: key).Normalize(), Token));
        Assert.NotNull(await store.FindAsync(kept.AttemptId, Token));
    }

    [Fact]
    public async Task Purging_removes_attempts_created_before_the_cutoff_and_keeps_the_rest()
    {
        var store = await StoreAsync();
        var key = "purge-" + Unique();
        var year = DateTimeOffset.Parse("2001-01-01T00:00:00Z").AddDays(Random.Shared.Next(0, 300));
        var message = (Samples.Message() with { Attachments = [new("a.bin", "application/octet-stream", [9])] }).Normalize();
        var old = NewAttempt(message: message, correlation: key, createdAt: year);
        var recent = NewAttempt(correlation: key, createdAt: year.AddDays(2));
        await store.TryCreateAsync(old, Token);
        await store.TryCreateAsync(recent, Token);
        await store.TryAppendAsync(old.AttemptId,
            new(new("e1", "to@example.com", DeliveryKind.Delivered, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow), Token);

        Assert.True(await store.PurgeAsync(year.AddDays(1), Token) >= 1);
        Assert.Null(await store.FindAsync(old.AttemptId, Token));
        Assert.Empty(await store.ReadEventsAsync(old.AttemptId, Token));
        Assert.NotNull(await store.FindAsync(recent.AttemptId, Token));
        Assert.Equal([recent.AttemptId], await store.SearchAsync(new AttemptQuery(CorrelationId: key).Normalize(), Token));
    }

    [Fact]
    public async Task Early_delivery_preserves_the_later_sender_receipt()
    {
        await using var harness = new Harness(store: await StoreAsync());
        var id = Guid.NewGuid();
        var receipt = id.ToString();
        var delivered = new DeliveryNotificationInput("first", "to@example.com", DeliveryKind.Delivered, DateTimeOffset.UtcNow);
        harness.Sender.Behavior = async _ =>
        {
            await harness.Audit.RecordAsync(id, null, null, delivered, Token);
            return new(true, receipt);
        };
        Assert.True((await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token)).OutcomePersisted);
        var audit = (await harness.Audit.GetAsync(id, Token))!;
        Assert.Equal(receipt, audit.Attempt.ProviderMessageId);
        Assert.NotNull(audit.Attempt.AcceptedBySdkAtUtc);
        Assert.Equal(SubmissionStatus.Pending, audit.Attempt.ResolvedFrom);
        Assert.Equal(DeliveryRecordResult.Recorded, await harness.Audit.RecordAsync(null, "test", receipt,
            delivered with { EventId = "later", Kind = DeliveryKind.Opened }, Token));
    }

    [Fact]
    public async Task Conflicting_duplicate_cannot_supply_new_delivery_evidence()
    {
        await using var harness = new Harness(store: await StoreAsync());
        harness.Sender.Behavior = _ => throw new TimeoutException();
        var id = Guid.NewGuid();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        var deferred = new DeliveryNotificationInput("same", "to@example.com", DeliveryKind.Deferred, DateTimeOffset.UtcNow);
        await harness.Audit.RecordAsync(id, null, null, deferred, Token);
        Assert.Equal(DeliveryRecordResult.Duplicate, await harness.Audit.RecordAsync(id, null, null, deferred with { Kind = DeliveryKind.Delivered }, Token));
        var audit = (await harness.Audit.GetAsync(id, Token))!;
        Assert.Equal(SubmissionStatus.Unknown, audit.Attempt.Status);
        Assert.Equal(DeliveryKind.Deferred, Assert.Single(audit.DeliveryEvents).Notification.Kind);
    }

    [Fact]
    public async Task Late_sender_completion_cannot_restore_a_deleted_attempt()
    {
        await using var harness = new Harness(store: await StoreAsync());
        var id = Guid.NewGuid();
        harness.Sender.Behavior = async _ =>
        {
            Assert.True(await harness.Audit.DeleteAsync(id, Token));
            return new(true, id.ToString());
        };
        Assert.False((await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token)).OutcomePersisted);
        Assert.Null(await harness.Audit.GetAsync(id, Token));
        Assert.Empty(await (await StoreAsync()).FindByProviderIdAsync("test", id.ToString(), Token));
    }

    [Fact]
    public async Task A_large_text_body_survives_completion_and_readback()
    {
        var store = await StoreAsync();
        var body = new string('a', 3 * 1024 * 1024);
        var attempt = NewAttempt(message: Samples.Message() with { Content = new("receipt", null, body) });
        Assert.True(await store.TryCreateAsync(attempt, Token));
        Assert.True(await store.CompleteAsync(attempt with { Status = SubmissionStatus.Accepted }, Token));
        Assert.Equal(body, (await store.FindAsync(attempt.AttemptId, Token))!.Message.Content.TextBody);
    }

    [Fact]
    public async Task Concurrent_creates_of_a_large_message_have_exactly_one_owner()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt(message: Samples.Message() with { Content = new("receipt", null, new string('a', 2 * 1024 * 1024)) });
        var created = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => store.TryCreateAsync(attempt, Token)));
        Assert.Single(created, true);
        Assert.Equal(attempt.Message.Content, (await store.FindAsync(attempt.AttemptId, Token))!.Message.Content);
    }

    [Fact]
    public async Task Search_pages_through_every_match_when_attempts_share_a_timestamp()
    {
        var store = await StoreAsync();
        var key = "page-" + Unique();
        var instant = DateTimeOffset.UtcNow.AddMinutes(-1);
        var attempts = Enumerable.Range(0, 7).Select(_ => NewAttempt(correlation: key, createdAt: instant))
            .Append(NewAttempt(correlation: key, createdAt: instant.AddSeconds(1)))
            .Append(NewAttempt(correlation: key, createdAt: instant.AddSeconds(-1)))
            .ToArray();
        foreach (var attempt in attempts) await store.TryCreateAsync(attempt, Token);

        var seen = new List<AttemptSummary>();
        var query = new AttemptQuery(key, Limit: 3).Normalize();
        while (await store.SearchSummariesAsync(query, Token) is { Count: > 0 } page)
        {
            seen.AddRange(page);
            Assert.True(seen.Count <= attempts.Length, "A page repeated earlier results.");
            query = query with { After = AttemptCursor.From(page[^1]) };
        }

        Assert.Equal(attempts.Select(a => a.AttemptId).Order(), seen.Select(s => s.AttemptId).Order());
        Assert.Equal(seen.OrderByDescending(s => s.CreatedAtUtc).Select(s => s.CreatedAtUtc), seen.Select(s => s.CreatedAtUtc));
    }

    [Fact]
    public async Task A_search_summary_follows_the_attempt_as_it_changes()
    {
        var store = await StoreAsync();
        var key = "summary-" + Unique();
        var attempt = NewAttempt(correlation: key, message: Samples.Message() with { Cc = [new("Copy@Example.com")] });
        await store.TryCreateAsync(attempt, Token);
        var completed = attempt with
        {
            Status = SubmissionStatus.Accepted,
            ProviderMessageId = "p-" + key,
            CompletedAtUtc = attempt.CreatedAtUtc.AddSeconds(1)
        };
        await store.CompleteAsync(completed, Token);

        var summary = Assert.Single(await store.SearchSummariesAsync(new AttemptQuery(key).Normalize(), Token));
        Assert.Equivalent(AttemptSummary.From(completed), summary, strict: true);
    }
}
