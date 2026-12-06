using SharpMail.Core.Exceptions;
using SharpMail.Core.Models;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Submission;

public sealed class SubmissionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accepted_send_is_recorded_with_provider_id()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        var result = await harness.Submission.SubmitAsync(id, "order-1", Samples.Message(), Token);
        Assert.Equal(SubmissionStatus.Accepted, result.Attempt.Status);
        Assert.Equal("provider-1", result.Attempt.ProviderMessageId);
        Assert.True(result.OutcomePersisted);
        Assert.False(result.Reused);
        Assert.Equal(SubmissionStatus.Accepted, (await harness.Store.FindAsync(id, Token))!.Status);
    }

    [Fact]
    public async Task Rejected_send_is_recorded_as_failed()
    {
        await using var harness = new Harness();
        harness.Sender.Behavior = _ => Task.FromResult(new EmailSendResult(false, FailureCode: "mailbox-full"));
        var result = await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token);
        Assert.Equal(SubmissionStatus.Failed, result.Attempt.Status);
        Assert.Equal("mailbox-full", result.Attempt.FailureCode);
    }

    [Fact]
    public async Task Repeating_an_unchanged_submission_returns_the_recorded_attempt_without_sending()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, "first", Samples.Message(), Token);
        var repeat = await harness.Submission.SubmitAsync(id, "second", Samples.Message(), Token);
        Assert.True(repeat.Reused);
        Assert.Equal("first", repeat.Attempt.CorrelationId);
        Assert.Single(harness.Sender.Sent);
    }

    [Fact]
    public async Task Changing_the_message_under_the_same_attempt_is_a_conflict()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        await Assert.ThrowsAsync<AttemptConflictException>(() =>
            harness.Submission.SubmitAsync(id, null, Samples.Message("Changed"), Token));
        Assert.Single(harness.Sender.Sent);
    }

    [Fact]
    public async Task Storage_failure_before_the_send_prevents_the_send()
    {
        await using var harness = new Harness();
        harness.Store.FailCreation = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token));
        Assert.Empty(harness.Sender.Sent);
    }

    [Fact]
    public async Task Failure_to_persist_the_outcome_is_reported_to_the_caller()
    {
        await using var harness = new Harness();
        harness.Store.FailCompletion = true;
        var result = await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token);
        Assert.False(result.OutcomePersisted);
        Assert.Equal(SubmissionStatus.Accepted, result.Attempt.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("two\nlines")]
    public async Task Invalid_subjects_are_rejected_before_storage(string subject)
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(subject), Token));
        Assert.Empty(harness.Sender.Sent);
    }
}
