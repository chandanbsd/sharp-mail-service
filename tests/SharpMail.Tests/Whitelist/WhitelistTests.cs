using Microsoft.Extensions.Configuration;
using SharpMail.Core.Options;
using SharpMail.Data.Models;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Whitelist;

public sealed class WhitelistTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Harness Redirecting(params string[] addresses) => new(options =>
    {
        options.RecipientWhitelist.Mode = WhitelistMode.Redirect;
        options.RecipientWhitelist.Addresses = addresses;
    });

    [Fact]
    public async Task Off_delivers_to_the_intended_recipients_and_ignores_leftover_addresses()
    {
        await using var harness = new Harness(options =>
        {
            options.RecipientWhitelist.Mode = WhitelistMode.Off;
            options.RecipientWhitelist.Addresses = ["qa@example.com"];
        });
        await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token);
        var sent = Assert.Single(harness.Sender.Sent);
        Assert.Equal(["to@example.com"], sent.To.Select(m => m.Address));
        Assert.Equal("<p>hi</p>", sent.Content.HtmlBody);
    }

    [Fact]
    public async Task Redirect_delivers_to_the_listed_addresses_only_with_the_original_recipients_shown()
    {
        await using var harness = Redirecting("qa1@example.com", "qa2@example.com", "QA1@example.com");
        await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token);
        var sent = Assert.Single(harness.Sender.Sent);
        Assert.Equal(["qa1@example.com", "qa2@example.com"], sent.To.Select(m => m.Address));
        Assert.Empty(sent.Cc);
        Assert.Empty(sent.Bcc);
        Assert.Contains("Original To: to@example.com", sent.Content.HtmlBody);
        Assert.Contains("Original Cc: cc@example.com", sent.Content.TextBody);
    }

    [Fact]
    public async Task Addresses_bind_from_a_json_array_and_an_override_replaces_them_by_position()
    {
        var configuration = Harness.Json(
            """{"SharpMail":{"RecipientWhitelist":{"Mode":"Redirect","Addresses":["qa1@example.com","qa2@example.com"]}}}""",
            """{"SharpMail":{"RecipientWhitelist":{"Addresses":["other1@example.com","other2@example.com"]}}}""");
        await using var harness = new Harness(configure: _ => { }, configuration: configuration);
        await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token);
        Assert.Equal(["other1@example.com", "other2@example.com"], Assert.Single(harness.Sender.Sent).To.Select(m => m.Address));
    }

    [Fact]
    public async Task Addresses_bind_from_indexed_environment_variable_keys()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SharpMail:RecipientWhitelist:Mode"] = "Redirect",
            ["SharpMail:RecipientWhitelist:Addresses:0"] = "qa1@example.com",
            ["SharpMail:RecipientWhitelist:Addresses:1"] = "QA1@example.com"
        }).Build();
        await using var harness = new Harness(configure: _ => { }, configuration: configuration);
        await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token);
        Assert.Equal(["qa1@example.com"], Assert.Single(harness.Sender.Sent).To.Select(m => m.Address));
    }

    [Fact]
    public async Task A_custom_header_template_replaces_the_built_in_one()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "header.txt.liquid"), "QA copy for {{ original_to | join: ';' }}\n", Token);
            await using var harness = new Harness(options =>
            {
                options.RecipientWhitelist.Mode = WhitelistMode.Redirect;
                options.RecipientWhitelist.Addresses = ["qa@example.com"];
                options.RecipientWhitelist.HeaderTemplateDirectory = directory.FullName;
            });
            await harness.Submission.SubmitAsync(harness.Submission.NewAttemptId(), null, Samples.Message(), Token);
            var sent = Assert.Single(harness.Sender.Sent);
            Assert.StartsWith("QA copy for to@example.com\nhi", sent.Content.TextBody);
            Assert.Contains("Original To:", sent.Content.HtmlBody);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task The_audit_records_the_redirected_message()
    {
        await using var harness = Redirecting("qa@example.com");
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        var stored = await harness.Store.FindAsync(id, Token);
        Assert.Equal(["qa@example.com"], stored!.Message.To.Select(m => m.Address));
    }

    [Fact]
    public async Task A_retry_with_the_original_message_is_recognised_while_redirecting()
    {
        await using var harness = Redirecting("qa@example.com");
        var id = harness.Submission.NewAttemptId();
        await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        var repeat = await harness.Submission.SubmitAsync(id, null, Samples.Message(), Token);
        Assert.True(repeat.Reused);
        Assert.Single(harness.Sender.Sent);
    }
}
