using SharpMail.Core.Models;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Audit;

public sealed class SearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_returns_summaries_without_message_bodies()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, "order-7", Samples.Message("Your receipt"), Token);
        var found = Assert.Single(await harness.Audit.SearchAsync(new AttemptQuery(CorrelationId: "order-7"), Token));
        Assert.Equal(id, found.AttemptId);
        Assert.Equal("Your receipt", found.Subject);
        Assert.Equal(SubmissionStatus.Accepted, found.Status);
        Assert.Contains("to@example.com", found.Recipients);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(501)]
    public async Task A_limit_outside_the_range_is_refused(int limit)
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Audit.SearchAsync(new AttemptQuery(Limit: limit), Token));
    }

    [Fact]
    public async Task An_inverted_date_range_is_refused()
    {
        await using var harness = new Harness();
        var now = DateTimeOffset.UtcNow;
        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Audit.SearchAsync(new AttemptQuery(CreatedFrom: now, CreatedBefore: now.AddDays(-1)), Token));
    }

    [Fact]
    public async Task Deleting_through_the_service_removes_the_attempt()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        Assert.True(await harness.Audit.DeleteAsync(id, Token));
        Assert.Null(await harness.Audit.GetAsync(id, Token));
        Assert.False(await harness.Audit.DeleteAsync(id, Token));
    }

    [Fact]
    public async Task Purge_refuses_a_time_that_is_not_in_the_past()
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Audit.PurgeAsync(DateTimeOffset.UtcNow.AddHours(1), Token));
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Audit.PurgeAsync(default, Token));
    }

    [Fact]
    public async Task Purge_removes_only_older_attempts()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        Assert.Equal(0, await harness.Audit.PurgeAsync(DateTimeOffset.UtcNow.AddDays(-1), Token));
        Assert.NotNull(await harness.Audit.GetAsync(id, Token));
    }
}
