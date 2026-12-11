using SharpMail.Data;
using SharpMail.Data.Models;
using SharpMail.Renderer.Liquid.Services;
using SharpMail.Templates.Models;
using Xunit;

namespace SharpMail.Tests.Redaction;

public sealed class LiquidRedactionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly EmailTemplate Reset = new(
        "Reset for {{ name }}",
        "<p>Hi {{ name }}</p><a href=\"https://x.test/r?t={{ token }}\">go</a> {{ code | upcase }}",
        "Hi {{ name }} code {{ code }} link {{ token | url_encode }}");

    private static Dictionary<string, object?> Model() => new()
    {
        ["name"] = "Alice",
        ["token"] = Sensitive.Value("s3cr3t/token"),
        ["code"] = Sensitive.Value("abc123")
    };

    [Fact]
    public async Task The_content_to_send_holds_the_secret_and_the_stored_copy_does_not()
    {
        using var outerRender = SensitiveRendering.Reveal();
        var result = await new LiquidEmailRenderer().RenderAsync(Reset, Model(), Token);
        Assert.Contains("t=s3cr3t/token", result.HtmlBody);
        Assert.Contains("ABC123", result.HtmlBody);
        Assert.Contains("link s3cr3t%2Ftoken", result.TextBody);
        var redacted = result.Redacted!;
        Assert.Equal("Reset for Alice", redacted.Subject);
        Assert.Equal("<p>Hi Alice</p><a href=\"https://x.test/r?t=[REDACTED]\">go</a> [REDACTED]", redacted.HtmlBody);
        Assert.Equal("Hi Alice code [REDACTED] link %5BREDACTED%5D", redacted.TextBody);
        Assert.DoesNotContain("abc123", AuditJson.Write(redacted), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_secret_in_the_subject_is_redacted_too()
    {
        var result = await new LiquidEmailRenderer().RenderAsync(new EmailTemplate("Code {{ code }}", null, "x"), Model(), Token);
        Assert.Equal("Code abc123", result.Subject);
        Assert.Equal("Code [REDACTED]", result.Redacted!.Subject);
    }

    [Fact]
    public async Task Content_without_secrets_has_no_redacted_copy()
    {
        var result = await new LiquidEmailRenderer().RenderAsync(new EmailTemplate("Hi {{ name }}", "<p>{{ name }}</p>", null),
            new Dictionary<string, object?> { ["name"] = "Alice" }, Token);
        Assert.Null(result.Redacted);
    }

    [Theory]
    [InlineData("{% if code %}x{% endif %}")]
    [InlineData("{% if code == 'abc123' %}x{% endif %}")]
    [InlineData("{% unless code %}x{% endunless %}")]
    [InlineData("{% case code %}{% when 'a' %}x{% endcase %}")]
    [InlineData("{{ code | plus: 1 }}")]
    public async Task A_template_cannot_branch_on_or_compare_a_secret(string body)
    {
        var template = new EmailTemplate("s", null, body);
        await Assert.ThrowsAsync<ArgumentException>(() => new LiquidEmailRenderer().RenderAsync(template, Model(), Token));
    }

    [Fact]
    public async Task Nested_objects_lists_and_plain_objects_are_navigable()
    {
        var model = new Dictionary<string, object?>
        {
            ["order"] = new Dictionary<string, object?>
            {
                ["number"] = 42,
                ["lines"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["sku"] = "a1", ["qty"] = 2 },
                    new { sku = "b2", qty = 3 }
                }
            },
            ["tags"] = new[] { "x", "y" },
            ["total"] = 12.5m,
            ["customer"] = new { Name = "Pat & Jo", Address = new { City = "Oslo" } }
        };
        var template = new EmailTemplate("Order {{ order.number }}",
            "{% for l in order.lines %}{{ l.sku }}x{{ l.qty }};{% endfor %}{{ tags | join: ',' }} {{ total }} {{ customer.Name }} {{ customer.Address.City }}", null);
        var result = await new LiquidEmailRenderer().RenderAsync(template, model, Token);
        Assert.Equal("Order 42", result.Subject);
        Assert.Equal("a1x2;b2x3;x,y 12.5 Pat &amp; Jo Oslo", result.HtmlBody);
        Assert.Null(result.Redacted);
    }

    [Fact]
    public async Task A_secret_inside_a_nested_model_is_found()
    {
        var model = new Dictionary<string, object?> { ["user"] = new Dictionary<string, object?> { ["otp"] = Sensitive.Value("998877") } };
        var result = await new LiquidEmailRenderer().RenderAsync(new EmailTemplate("s", null, "OTP {{ user.otp }}"), model, Token);
        Assert.Equal("OTP 998877", result.TextBody);
        Assert.Equal("OTP [REDACTED]", result.Redacted!.TextBody);
    }

    [Fact]
    public async Task A_model_nested_too_deeply_is_rejected()
    {
        object? model = "leaf";
        for (var i = 0; i < 30; i++) model = new Dictionary<string, object?> { ["n"] = model };
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new LiquidEmailRenderer().RenderAsync(new EmailTemplate("s", null, "x"), new Dictionary<string, object?> { ["deep"] = model }, Token));
    }
}
