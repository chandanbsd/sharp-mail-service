using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SharpMail.Renderer.Liquid.Extensions;
using SharpMail.Renderer.Liquid.Services;
using SharpMail.Renderer.Razor.Extensions;
using SharpMail.Renderer.Razor.Services;
using SharpMail.Templates.Interfaces;
using Xunit;

namespace SharpMail.Tests.Rendering;

public sealed class RendererRegistrationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Razor_renders_in_a_worker_host_without_a_web_application()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddRazorEmailTemplates(typeof(SharpMail.Rendering.Templates.TemplateAssembly).Assembly);
        using var host = builder.Build();
        await using var scope = host.Services.CreateAsyncScope();
        var renderer = scope.ServiceProvider.GetRequiredService<ITemplateRenderer>();
        var result = await renderer.RenderAsync("reset", new Dictionary<string, object?> { ["name"] = "Alice", ["token"] = "t", ["code"] = "c" }, Token);
        Assert.Contains("Alice", result.HtmlBody);
    }

    [Fact]
    public void One_renderer_becomes_the_default()
    {
        using var liquid = new ServiceCollection().AddLiquidEmailTemplates().BuildServiceProvider();
        Assert.IsType<LiquidEmailRenderer>(liquid.GetRequiredService<ITemplateRenderer>());
        var razor = Host.CreateApplicationBuilder();
        razor.Services.AddRazorEmailTemplates(typeof(SharpMail.Rendering.Templates.TemplateAssembly).Assembly);
        using var host = razor.Build();
        using var scope = host.Services.CreateScope();
        Assert.IsType<RazorEmailRenderer>(scope.ServiceProvider.GetRequiredService<ITemplateRenderer>());
    }

    [Fact]
    public void Two_renderers_make_the_default_ambiguous_with_a_clear_error()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddLiquidEmailTemplates();
        builder.Services.AddRazorEmailTemplates(typeof(SharpMail.Rendering.Templates.TemplateAssembly).Assembly);
        using var host = builder.Build();
        using var scope = host.Services.CreateScope();
        var error = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ITemplateRenderer>());
        Assert.Contains("ambiguous", error.Message);
        Assert.Contains(nameof(LiquidEmailRenderer), error.Message);
        Assert.Contains(nameof(RazorEmailRenderer), error.Message);
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<LiquidEmailRenderer>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RazorEmailRenderer>());
    }

    [Fact]
    public void Registering_the_same_renderer_twice_is_not_ambiguous()
    {
        using var provider = new ServiceCollection().AddLiquidEmailTemplates().AddLiquidEmailTemplates().BuildServiceProvider();
        Assert.IsType<LiquidEmailRenderer>(provider.GetRequiredService<ITemplateRenderer>());
    }
}
