using SharpMail.Core.Models;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Audit;

public sealed class ResolutionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<Guid> UnknownAttemptAsync(Harness harness)
    {
        harness.Sender.Behavior = _ => throw new TimeoutException();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        return id;
    }

    [Theory]
    [InlineData(SubmissionStatus.Accepted)]
    [InlineData(SubmissionStatus.Failed)]
    public async Task A_host_can_resolve_an_unknown_attempt_with_a_reason(SubmissionStatus status)
    {
        await using var harness = new Harness();
        var id = await UnknownAttemptAsync(harness);
        Assert.Equal(AttemptResolutionResult.Resolved, await harness.Audit.ResolveAsync(id, status, "checked the provider log", Token));
        var attempt = (await harness.Audit.GetAsync(id, Token))!.Attempt;
        Assert.Equal(status, attempt.Status);
        Assert.Equal("checked the provider log", attempt.ResolutionReason);
        Assert.NotNull(attempt.ResolvedAtUtc);
        Assert.Single(harness.Sender.Sent);
    }

    [Fact]
    public async Task A_finished_attempt_cannot_be_resolved_again()
    {
        await using var harness = new Harness();
        var id = await UnknownAttemptAsync(harness);
        await harness.Audit.ResolveAsync(id, SubmissionStatus.Failed, "first", Token);
        Assert.Equal(AttemptResolutionResult.NotResolvable, await harness.Audit.ResolveAsync(id, SubmissionStatus.Accepted, "second", Token));
    }

    [Fact]
    public async Task A_missing_attempt_is_reported()
    {
        await using var harness = new Harness();
        Assert.Equal(AttemptResolutionResult.NotFound, await harness.Audit.ResolveAsync(Guid.NewGuid(), SubmissionStatus.Failed, "x", Token));
    }

    [Fact]
    public async Task An_accepted_attempt_is_not_resolvable()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        Assert.Equal(AttemptResolutionResult.NotResolvable, await harness.Audit.ResolveAsync(id, SubmissionStatus.Failed, "x", Token));
    }

    [Theory]
    [InlineData(SubmissionStatus.Pending, "reason")]
    [InlineData(SubmissionStatus.Unknown, "reason")]
    [InlineData(SubmissionStatus.Accepted, " ")]
    public async Task Invalid_resolutions_are_rejected(SubmissionStatus status, string reason)
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Audit.ResolveAsync(Guid.NewGuid(), status, reason, Token));
    }
}
