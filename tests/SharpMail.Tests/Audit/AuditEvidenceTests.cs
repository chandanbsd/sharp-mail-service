using Microsoft.Extensions.Logging;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Audit;

/// <summary>What an operator can still learn after the audit record itself has changed or gone.</summary>
public sealed class AuditEvidenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deleting_logs_who_asked_and_what_happened()
    {
        await using var harness = new Harness();
        var id = Guid.NewGuid();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);

        Assert.True(await harness.Audit.DeleteAsync(id, "ops@example.com", Token));

        var messages = harness.Logs.Entries.Select(e => e.Message).ToArray();
        Assert.Contains($"Deletion of attempt {id} requested by ops@example.com", messages);
        Assert.Contains($"Deletion of attempt {id} by ops@example.com finished, removed: True", messages);
    }

    [Fact]
    public async Task Purging_logs_who_asked_and_how_many_records_went()
    {
        await using var harness = new Harness();
        await harness.Submission.SubmitAsync(Guid.NewGuid(), null, Samples.Message(), Token);

        Assert.Equal(1, await harness.Audit.PurgeAsync(DateTimeOffset.UtcNow, "retention-job", Token));

        Assert.Contains(harness.Logs.Entries, e => e.Message.Contains("by retention-job removed 1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleting_without_an_actor_is_refused()
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Audit.DeleteAsync(Guid.NewGuid(), " ", Token));
    }

    [Fact]
    public async Task An_unmatched_report_is_logged_without_the_recipient_address()
    {
        await using var harness = new Harness();
        var report = new DeliveryNotificationInput("event-9", "private@example.com", DeliveryKind.Bounced, DateTimeOffset.UtcNow);

        Assert.Equal(DeliveryRecordResult.Unmatched, await harness.Audit.RecordAsync(null, "smtp", "unknown-id", report, Token));

        var warning = Assert.Single(harness.Logs.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("event-9", warning.Message, StringComparison.Ordinal);
        Assert.Contains("unknown-id", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private@example.com", warning.Message, StringComparison.Ordinal);
    }
}
