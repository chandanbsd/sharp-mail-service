using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Audit;

public sealed class DeliveryEventTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DeliveryNotificationInput Notification(string eventId = "e1", string role = "To", int index = 0) =>
        new(eventId, role, index, DeliveryKind.Delivered, DateTimeOffset.UtcNow);

    [Fact]
    public async Task A_repeated_event_is_not_appended_twice()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        Assert.True(await harness.Audit.RecordAsync(id, null, null, Notification(), Token));
        Assert.False(await harness.Audit.RecordAsync(id, null, null, Notification(), Token));
        Assert.Single((await harness.Audit.GetAsync(id, Token))!.DeliveryEvents);
    }

    [Fact]
    public async Task An_unknown_attempt_matches_nothing()
    {
        await using var harness = new Harness();
        Assert.Null(await harness.Audit.RecordAsync(Guid.NewGuid(), null, null, Notification(), Token));
    }

    [Fact]
    public async Task A_recipient_outside_the_stored_list_is_rejected()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Audit.RecordAsync(id, null, null, Notification(index: 5), Token));
    }

    [Fact]
    public async Task A_provider_message_id_resolves_the_attempt()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        Assert.True(await harness.Audit.RecordAsync(null, "test", "provider-1", Notification(), Token));
        Assert.Single((await harness.Audit.GetAsync(id, Token))!.DeliveryEvents);
    }
}
