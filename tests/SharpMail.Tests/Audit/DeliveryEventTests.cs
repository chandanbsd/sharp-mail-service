using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Audit;

public sealed class DeliveryEventTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DeliveryNotificationInput Notification(string eventId = "e1", string address = "to@example.com", DeliveryKind kind = DeliveryKind.Delivered) =>
        new(eventId, address, kind, DateTimeOffset.UtcNow);

    private static async Task<Guid> SubmitAsync(Harness harness)
    {
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        return id;
    }

    [Fact]
    public async Task A_repeated_event_is_recorded_once()
    {
        await using var harness = new Harness();
        var id = await SubmitAsync(harness);
        Assert.Equal(DeliveryRecordResult.Recorded, await harness.Audit.RecordAsync(id, null, null, Notification(), Token));
        Assert.Equal(DeliveryRecordResult.Duplicate, await harness.Audit.RecordAsync(id, null, null, Notification(), Token));
        Assert.Single((await harness.Audit.GetAsync(id, Token))!.DeliveryEvents);
    }

    [Fact]
    public async Task The_same_event_for_another_address_is_a_separate_event()
    {
        await using var harness = new Harness();
        var id = await SubmitAsync(harness);
        await harness.Audit.RecordAsync(id, null, null, Notification(address: "to@example.com"), Token);
        Assert.Equal(DeliveryRecordResult.Recorded, await harness.Audit.RecordAsync(id, null, null, Notification(address: "cc@example.com"), Token));
    }

    [Fact]
    public async Task Address_case_does_not_matter()
    {
        await using var harness = new Harness();
        var id = await SubmitAsync(harness);
        await harness.Audit.RecordAsync(id, null, null, Notification(address: "TO@Example.com"), Token);
        Assert.Equal(DeliveryRecordResult.Duplicate, await harness.Audit.RecordAsync(id, null, null, Notification(address: "to@example.com"), Token));
        Assert.Equal("to@example.com", (await harness.Audit.GetAsync(id, Token))!.DeliveryEvents.Single().Notification.RecipientAddress);
    }

    [Fact]
    public async Task An_unknown_attempt_is_unmatched()
    {
        await using var harness = new Harness();
        Assert.Equal(DeliveryRecordResult.Unmatched, await harness.Audit.RecordAsync(Guid.NewGuid(), null, null, Notification(), Token));
    }

    [Fact]
    public async Task An_address_outside_the_stored_recipients_is_rejected()
    {
        await using var harness = new Harness();
        var id = await SubmitAsync(harness);
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Audit.RecordAsync(id, null, null, Notification(address: "stranger@example.com"), Token));
    }

    [Fact]
    public async Task A_provider_message_id_resolves_the_attempt()
    {
        await using var harness = new Harness();
        var id = await SubmitAsync(harness);
        Assert.Equal(DeliveryRecordResult.Recorded, await harness.Audit.RecordAsync(null, "test", "provider-1", Notification(), Token));
        Assert.Single((await harness.Audit.GetAsync(id, Token))!.DeliveryEvents);
        Assert.Equal(DeliveryRecordResult.Unmatched, await harness.Audit.RecordAsync(null, "test", "other", Notification(), Token));
    }

    [Theory]
    [InlineData(DeliveryKind.Complained)]
    [InlineData(DeliveryKind.Suppressed)]
    [InlineData(DeliveryKind.Opened)]
    [InlineData(DeliveryKind.Bounced)]
    public async Task The_new_and_negative_kinds_are_recorded_without_changing_the_status(DeliveryKind kind)
    {
        await using var harness = new Harness();
        var id = await SubmitAsync(harness);
        await harness.Audit.RecordAsync(id, null, null, Notification(kind: kind), Token);
        Assert.Equal(kind, (await harness.Audit.GetAsync(id, Token))!.DeliveryEvents.Single().Notification.Kind);
        Assert.Equal(SubmissionStatus.Accepted, (await harness.Audit.GetAsync(id, Token))!.Attempt.Status);
    }

    [Fact]
    public async Task A_delivered_event_resolves_an_unknown_attempt_as_accepted()
    {
        await using var harness = new Harness();
        harness.Sender.Behavior = _ => throw new TimeoutException();
        var id = await SubmitAsync(harness);
        Assert.Equal(SubmissionStatus.Unknown, (await harness.Audit.GetAsync(id, Token))!.Attempt.Status);
        await harness.Audit.RecordAsync(id, null, null, Notification("evt-9"), Token);
        var attempt = (await harness.Audit.GetAsync(id, Token))!.Attempt;
        Assert.Equal(SubmissionStatus.Accepted, attempt.Status);
        Assert.Equal("Delivered event evt-9", attempt.ResolutionReason);
        Assert.Single(harness.Sender.Sent);
    }

    [Fact]
    public async Task A_bounce_does_not_resolve_an_unknown_attempt()
    {
        await using var harness = new Harness();
        harness.Sender.Behavior = _ => throw new TimeoutException();
        var id = await SubmitAsync(harness);
        await harness.Audit.RecordAsync(id, null, null, Notification(kind: DeliveryKind.Bounced), Token);
        Assert.Equal(SubmissionStatus.Unknown, (await harness.Audit.GetAsync(id, Token))!.Attempt.Status);
    }
}
