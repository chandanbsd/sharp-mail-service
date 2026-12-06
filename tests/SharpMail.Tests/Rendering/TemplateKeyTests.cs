using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using SharpMail.Context.AzureBlobStorage.Extensions;
using SharpMail.Context.AzureSqlServer.Extensions;
using SharpMail.Renderer.Liquid.Services;
using SharpMail.Templates;
using SharpMail.Templates.Models;
using Xunit;

namespace SharpMail.Tests.Rendering;

public sealed class TemplateKeyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("receipt")]
    [InlineData("orders/receipt-v2")]
    [InlineData("account/password_reset")]
    public void Lowercase_keys_are_accepted(string key) => TemplateKey.Validate(key);

    [Theory]
    [InlineData("Receipt")]
    [InlineData("orders/Receipt")]
    [InlineData("../receipt")]
    [InlineData("orders//receipt")]
    [InlineData("orders/receipt/")]
    [InlineData("a b")]
    [InlineData("")]
    public void Other_keys_are_refused(string key) => Assert.Throws<ArgumentException>(() => TemplateKey.Validate(key));

    [Fact]
    public async Task The_same_template_text_renders_the_same_every_time()
    {
        var renderer = new LiquidEmailRenderer();
        var template = new EmailTemplate("Hi {{ name }}", "<p>{{ name }}</p>", null);
        var model = new Dictionary<string, object?> { ["name"] = "Ann" };
        var first = await renderer.RenderAsync(template, model, Token);
        var second = await renderer.RenderAsync(template, new Dictionary<string, object?> { ["name"] = "Bo" }, Token);
        Assert.Equal("Hi Ann", first.Subject);
        Assert.Equal("Hi Bo", second.Subject);
    }

    [Fact]
    public void A_second_audit_store_is_refused()
    {
        var services = new ServiceCollection().AddBlobEmailAudit(new BlobContainerClient("UseDevelopmentStorage=true", "x"));
        var error = Assert.Throws<InvalidOperationException>(() => services.AddSqlEmailAudit("Server=.;Database=x"));
        Assert.Contains("already registered", error.Message);
    }
}
