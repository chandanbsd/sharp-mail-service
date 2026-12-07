using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SharpMail.Core.Extensions;
using SharpMail.Core.Options;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Whitelist;

public sealed class WhitelistConfigurationTests
{
    private static OptionsValidationException Failure(string json)
    {
        var services = new ServiceCollection().AddSingleton(Harness.Json(json)).AddSharpMail<ScriptedSender>();
        using var provider = services.BuildServiceProvider();
        return Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<SharpMailOptions>>().Value);
    }

    [Theory]
    [InlineData("{}", "Mode")]
    [InlineData("""{"SharpMail":{}}""", "Mode")]
    [InlineData("""{"SharpMail":{"RecipientWhitelist":{"Mode":"Redirect"}}}""", "at least one address")]
    [InlineData("""{"SharpMail":{"RecipientWhitelist":{"Mode":"Redirect","Addresses":["not-an-address"]}}}""", "not a valid email")]
    [InlineData("""{"SharpMail":{"RecipientWhitelist":{"Mode":"Redirect","Addresses":["a@example.com;b@example.com"]}}}""", "not a valid email")]
    [InlineData("""{"SharpMail":{"RecipientWhitelist":{"Mode":"Redirect","Addresses":"a@example.com"}}}""", "JSON array")]
    [InlineData("""{"SharpMail":{"RecipientWhitelist":{"Mode":"Off"},"FingerprintKey":"short"}}""", "at least 16")]
    [InlineData("""{"SharpMail":{"RecipientWhitelist":{"Mode":"Off"},"MaxRecipients":0}}""", "MaxRecipients")]
    [InlineData("""{"SharpMail":{"RecipientWhitelist":{"Mode":"Off","Adresses":["a@example.com"]}}}""", "Unknown setting")]
    [InlineData("""{"SharpMail":{"RecipientWhitelst":{"Mode":"Off"}}}""", "Unknown setting")]
    public void Invalid_configuration_is_reported(string json, string expected) =>
        Assert.Contains(expected, string.Join(' ', Failure(json).Failures));

    [Fact]
    public async Task A_host_with_invalid_configuration_does_not_start()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSharpMail<ScriptedSender>();
        using var host = builder.Build();
        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_host_with_a_stated_mode_starts()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["SharpMail:RecipientWhitelist:Mode"] = "Off" });
        builder.Services.AddSharpMail<ScriptedSender>();
        using var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }
}
