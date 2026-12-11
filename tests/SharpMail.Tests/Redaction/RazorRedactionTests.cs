using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using SharpMail.Data.Models;
using SharpMail.Renderer.Razor.Extensions;
using SharpMail.Renderer.Razor.Services;
using Xunit;

namespace SharpMail.Tests.Redaction;

public sealed class RazorRedactionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<RazorEmailRenderer> RendererAsync(Action<IServiceCollection>? also = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddRazorEmailTemplates(typeof(SharpMail.Rendering.Templates.TemplateAssembly).Assembly);
        also?.Invoke(builder.Services);
        var app = builder.Build();
        var scope = app.Services.CreateAsyncScope();
        await Task.CompletedTask;
        return scope.ServiceProvider.GetRequiredService<RazorEmailRenderer>();
    }

    [Fact]
    public async Task Razor_keeps_the_secret_in_the_content_to_send_and_out_of_the_stored_copy()
    {
        using var outerRender = SensitiveRendering.Reveal();
        var renderer = await RendererAsync();
        var model = new Dictionary<string, object?>
        {
            ["name"] = "Alice",
            ["token"] = Sensitive.Value("s3cr3t"),
            ["code"] = Sensitive.Value("abc123")
        };
        var result = await renderer.RenderAsync("reset", model, Token);
        Assert.Contains("t=s3cr3t", result.HtmlBody);
        Assert.Contains("Code abc123", result.HtmlBody);
        Assert.Contains("code abc123", result.TextBody);
        var redacted = result.Redacted!;
        Assert.Contains("t=[REDACTED]", redacted.HtmlBody);
        Assert.Contains("Code [REDACTED]", redacted.HtmlBody);
        Assert.Contains("code [REDACTED]", redacted.TextBody);
        Assert.DoesNotContain("abc123", redacted.HtmlBody + redacted.TextBody + redacted.Subject);
    }

    [Fact]
    public async Task Razor_content_without_secrets_has_no_redacted_copy()
    {
        var renderer = await RendererAsync();
        var result = await renderer.RenderAsync("receipt", new Dictionary<string, object?> { ["name"] = "Alice" }, Token);
        Assert.Null(result.Redacted);
    }
}
