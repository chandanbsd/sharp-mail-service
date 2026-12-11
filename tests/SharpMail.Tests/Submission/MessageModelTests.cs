using System.Collections.Immutable;
using SharpMail.Core.Exceptions;
using SharpMail.Core.Options;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Submission;

public sealed class MessageModelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static EmailMessageInput WithAttachment(AttachmentInput attachment) =>
        Samples.Message() with { Attachments = [attachment] };

    private static readonly AttachmentInput Pdf = new("invoice.pdf", "application/pdf", [1, 2, 3, 4]);

    [Fact]
    public async Task Omitted_optional_lists_are_valid()
    {
        await using var harness = new Harness();
        var message = new EmailMessageInput(new("sender@example.com"), [new("to@example.com")], default, default, null, new("Hi", null, "body"));
        var result = await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, message, Token);
        Assert.Equal(SubmissionStatus.Accepted, result.Attempt.Status);
        Assert.Empty(harness.Sender.Sent.Single().Cc);
        Assert.Empty(harness.Sender.Sent.Single().Headers);
    }

    [Fact]
    public async Task Attachments_headers_and_sizes_are_stored_and_sent()
    {
        await using var harness = new Harness();
        var message = Samples.Message() with
        {
            Attachments = [Pdf, new("logo.png", "image/png", [9, 9], ContentId: "logo")],
            Headers = [new("List-Unsubscribe", "<mailto:unsub@example.com>")]
        };
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, message, Token);
        var sent = harness.Sender.Sent.Single();
        Assert.Equal([4L, 2L], sent.Attachments.Select(a => a.Length));
        var stored = (await harness.Store.FindAsync(id, Token))!.Message;
        Assert.Equal([1, 2, 3, 4], stored.Attachments[0].Content);
        Assert.Equal("logo", stored.Attachments[1].ContentId);
        Assert.Equal("List-Unsubscribe", stored.Headers.Single().Name);
    }

    [Fact]
    public async Task A_retry_is_recognised_and_a_changed_attachment_or_header_conflicts()
    {
        await using var harness = new Harness();
        var id = harness.Submission.NewAttemptId();
        var message = WithAttachment(Pdf) with { Headers = [new("X-Campaign", "a")] };
        await harness.Submission.SubmitAsync(id, null, message, Token);
        Assert.True((await harness.Submission.SubmitAsync(id, null, message, Token)).Reused);
        await Assert.ThrowsAsync<AttemptConflictException>(() =>
            harness.Submission.SubmitAsync(id, null, WithAttachment(Pdf with { Content = [1, 2, 3, 5] }) with { Headers = [new("X-Campaign", "a")] }, Token));
        await Assert.ThrowsAsync<AttemptConflictException>(() =>
            harness.Submission.SubmitAsync(id, null, message with { Headers = [new("X-Campaign", "b")] }, Token));
    }

    [Theory]
    [InlineData("To")]
    [InlineData("subject")]
    [InlineData("Message-ID")]
    [InlineData("X-SharpMail-Attempt")]
    [InlineData("Bad Name")]
    [InlineData("")]
    public async Task Reserved_or_malformed_header_names_are_rejected(string name)
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message() with { Headers = [new(name, "v")] }, Token));
        Assert.Empty(harness.Sender.Sent);
    }

    [Fact]
    public async Task A_header_value_with_a_line_break_is_rejected()
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message() with { Headers = [new("X-A", "a\r\nBcc: x@y.com")] }, Token));
    }

    [Theory]
    [InlineData("../etc/passwd", "text/plain")]
    [InlineData("a\\b.txt", "text/plain")]
    [InlineData("", "text/plain")]
    [InlineData("a.txt", "not a type")]
    public async Task Invalid_attachment_names_and_types_are_rejected(string fileName, string contentType)
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, WithAttachment(new(fileName, contentType, [1])), Token));
    }

    [Fact]
    public async Task Duplicate_content_ids_are_rejected()
    {
        await using var harness = new Harness();
        var message = Samples.Message() with { Attachments = [new("a.png", "image/png", [1], "x"), new("b.png", "image/png", [1], "x")] };
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, message, Token));
    }

    [Fact]
    public async Task A_message_over_the_size_limit_is_rejected_before_storage_or_sending()
    {
        await using var harness = new Harness(options =>
        {
            options.RecipientWhitelist.Mode = WhitelistMode.Off;
            options.MaxMessageBytes = 1000;
        });
        await Assert.ThrowsAsync<ArgumentException>(() =>
            harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, WithAttachment(new("big.bin", "application/octet-stream", new byte[2000])), Token));
        Assert.Empty(harness.Sender.Sent);
        Assert.Empty(harness.Store.Attempts);
    }

    [Fact]
    public async Task A_message_exactly_at_the_limit_is_accepted()
    {
        await using var harness = new Harness();
        var message = Samples.Message();
        var limit = message.Normalize().SizeInBytes() + 10;
        await using var tight = new Harness(options =>
        {
            options.RecipientWhitelist.Mode = WhitelistMode.Off;
            options.MaxMessageBytes = limit;
        });
        var result = await tight.Submission.SubmitAsync(tight.Submission.NewAttemptId(), null, WithAttachment(new("ten.bin", "application/octet-stream", new byte[10])) with { Content = message.Content }, Token);
        Assert.Equal(SubmissionStatus.Accepted, result.Attempt.Status);
    }

    [Fact]
    public async Task Too_many_recipients_are_rejected()
    {
        await using var harness = new Harness(options =>
        {
            options.RecipientWhitelist.Mode = WhitelistMode.Off;
            options.MaxRecipients = 2;
        });
        var message = Samples.Message() with { To = [new("a@example.com"), new("b@example.com")], Cc = [new("c@example.com")] };
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, message, Token));
    }

    [Fact]
    public async Task A_message_without_any_recipient_is_rejected()
    {
        await using var harness = new Harness();
        var message = Samples.Message() with { To = ImmutableArray<MailboxInput>.Empty, Cc = [] };
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, message, Token));
    }

    [Fact]
    public async Task Sender_mutation_cannot_change_the_callers_file_or_the_audit()
    {
        await using var harness = new Harness();
        byte[] bytes = [1, 2, 3];
        harness.Sender.Behavior = message =>
        {
            message.Attachments[0].Content![0] = 9;
            return Task.FromResult(new SharpMail.Core.Models.EmailSendResult(true));
        };
        var id = Guid.NewGuid();
        await harness.Submission.SubmitAsync(id, null, WithAttachment(new("a.bin", "application/octet-stream", bytes)), Token);
        Assert.Equal(1, bytes[0]);
        Assert.Equal(bytes, (await harness.Audit.GetAsync(id, Token))!.Attempt.Message.Attachments[0].Content);
    }

    [Fact]
    public async Task Redirected_envelope_respects_recipient_limit()
    {
        await using var harness = new Harness(options =>
        {
            options.MaxRecipients = 1;
            options.RecipientWhitelist.Mode = WhitelistMode.Redirect;
            options.RecipientWhitelist.Addresses = ["one@example.com", "two@example.com"];
        });
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Submission.SubmitAsync(Guid.NewGuid(), null,
            Samples.Message() with { Cc = [] }, Token));
        Assert.Empty(harness.Sender.Sent);
    }
}
