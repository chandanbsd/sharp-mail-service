using SharpMail.Core.Exceptions;
using SharpMail.Core.Options;
using SharpMail.Data;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Redaction;

public sealed class SubmissionRedactionTests
{
    private const string Key = "a-sixteen-char-key-or-longer";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Harness WithKey(Action<SharpMailOptions>? more = null) => new(options =>
    {
        options.RecipientWhitelist.Mode = WhitelistMode.Off;
        options.FingerprintKey = Key;
        more?.Invoke(options);
    });

    private static EmailMessageInput Message(string code = "482913") =>
        Samples.Message() with
        {
            Content = new("Your code is " + code, "<p>Code " + code + "</p>", "Code " + code,
                new RedactedContent("Your code is [REDACTED]", "<p>Code [REDACTED]</p>", "Code [REDACTED]"))
        };

    [Fact]
    public async Task The_sender_gets_the_secret_and_the_audit_gets_the_placeholder()
    {
        await using var harness = WithKey();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Message(), Token);
        var sent = Assert.Single(harness.Sender.Sent);
        Assert.Equal("Code 482913", sent.Content.TextBody);
        Assert.Null(sent.Content.Redacted);
        var stored = (await harness.Store.FindAsync(id, Token))!;
        Assert.Equal("Your code is [REDACTED]", stored.Message.Content.Subject);
        Assert.Equal("<p>Code [REDACTED]</p>", stored.Message.Content.HtmlBody);
        Assert.Null(stored.Message.Content.Redacted);
        Assert.DoesNotContain("482913", AuditJson.Write(stored));
    }

    [Fact]
    public async Task The_stored_fingerprint_is_keyed_and_reveals_nothing_about_the_secret()
    {
        await using var harness = WithKey();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Message(), Token);
        var stored = (await harness.Store.FindAsync(id, Token))!;
        Assert.StartsWith("v1:hmac:", stored.MessageFingerprint);
        await using var otherKey = WithKey(options => options.FingerprintKey = "a-completely-different-key");
        var otherId = otherKey.Submission.NewAttemptId();
        await otherKey.Submission.SubmitAsync(otherId, null, Message(), Token);
        Assert.NotEqual(stored.MessageFingerprint, (await otherKey.Store.FindAsync(otherId, Token))!.MessageFingerprint);
    }

    [Fact]
    public async Task Sending_a_secret_without_a_key_fails_before_anything_is_stored_or_sent()
    {
        await using var harness = new Harness();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Message(), Token));
        Assert.Empty(harness.Sender.Sent);
        Assert.Empty(harness.Store.Attempts);
    }

    [Fact]
    public async Task A_retry_with_the_same_secret_is_recognised_and_a_different_secret_conflicts()
    {
        await using var harness = WithKey();
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Message(), Token);
        Assert.True((await harness.Submission.SubmitAsync(id, null, Message(), Token)).Reused);
        await Assert.ThrowsAsync<AttemptConflictException>(() => harness.Submission.SubmitAsync(id, null, Message("111111"), Token));
        Assert.Single(harness.Sender.Sent);
    }

    [Fact]
    public async Task A_sensitive_attachment_is_sent_but_stored_without_its_content()
    {
        await using var harness = WithKey();
        var message = Samples.Message() with { Attachments = [new("statement.pdf", "application/pdf", [1, 2, 3, 4, 5], IsSensitive: true)] };
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, message, Token);
        Assert.Equal([1, 2, 3, 4, 5], Assert.Single(harness.Sender.Sent).Attachments[0].Content);
        var attachment = (await harness.Store.FindAsync(id, Token))!.Message.Attachments.Single();
        Assert.Null(attachment.Content);
        Assert.Equal(5, attachment.Length);
        Assert.Equal("statement.pdf", attachment.FileName);
        Assert.True(attachment.IsSensitive);
    }

    [Fact]
    public async Task The_whitelist_header_is_added_to_both_the_sent_and_the_stored_content()
    {
        await using var harness = WithKey(options =>
        {
            options.RecipientWhitelist.Mode = WhitelistMode.Redirect;
            options.RecipientWhitelist.Addresses = ["qa@example.com"];
        });
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Message(), Token);
        Assert.Contains("Original To: to@example.com", Assert.Single(harness.Sender.Sent).Content.TextBody);
        var stored = (await harness.Store.FindAsync(id, Token))!.Message.Content;
        Assert.Contains("Original To: to@example.com", stored.TextBody);
        Assert.Contains("Code [REDACTED]", stored.TextBody);
        Assert.DoesNotContain("482913", AuditJson.Write(stored));
    }

    [Theory]
    [InlineData("", "<p>x</p>", "t")]
    [InlineData("two\nlines", "<p>x</p>", "t")]
    public async Task A_malformed_redacted_copy_is_rejected(string subject, string html, string text)
    {
        await using var harness = WithKey();
        var message = Samples.Message() with { Content = new("S", "<p>x</p>", "t", new RedactedContent(subject, html, text)) };
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, message, Token));
    }

    [Fact]
    public async Task A_redacted_copy_must_have_the_same_bodies_as_the_content_to_send()
    {
        await using var harness = WithKey();
        var message = Samples.Message() with { Content = new("S", "<p>x</p>", "t", new RedactedContent("S", null, "t")) };
        await Assert.ThrowsAsync<ArgumentException>(() => harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, message, Token));
    }

    [Fact]
    public async Task A_message_without_secrets_needs_no_key()
    {
        await using var harness = new Harness();
        var result = await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token);
        Assert.StartsWith("v1:sha256:", (await harness.Store.FindAsync(result.Attempt.AttemptId, Token))!.MessageFingerprint);
    }

    [Fact]
    public async Task Retired_key_verifies_an_existing_sensitive_attempt()
    {
        await using var original = WithKey();
        var id = Guid.NewGuid();
        await original.Submission.SubmitAsync(id, null, Message(), Token);
        var existing = (await original.Store.FindAsync(id, Token))!;
        await using var rotated = WithKey(options =>
        {
            options.FingerprintKey = "replacement-fingerprint-key";
            options.PreviousFingerprintKeys = [Key];
        });
        await rotated.Store.TryCreateAsync(existing, Token);
        Assert.True((await rotated.Submission.SubmitAsync(id, null, Message(), Token)).Reused);
        Assert.Empty(rotated.Sender.Sent);
    }
}
