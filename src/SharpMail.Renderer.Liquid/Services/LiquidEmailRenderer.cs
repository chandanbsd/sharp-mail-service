using System.Text.Encodings.Web;
using Fluid;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Models;
using SharpMail.Templates;
using SharpMail.Templates.Interfaces;
using SharpMail.Templates.Models;

namespace SharpMail.Renderer.Liquid.Services;

public sealed class LiquidEmailRenderer(IEmailTemplateSource? source = null) : ITemplateRenderer
{
    private readonly FluidParser parser = new();
    private readonly TemplateOptions options = new TemplateOptionsBuilder().WithStrictVariables(true)
        .WithStrictFilters(true).WithMaxSteps(100_000).Build();

    public async Task<TemplateRenderResult> RenderAsync(string templateKey, IReadOnlyDictionary<string, string> model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (source is null) throw new InvalidOperationException("Register a template source to render by key, or supply EmailTemplate content.");
        var template = await source.GetAsync(templateKey, cancellationToken)
            ?? throw new ArgumentException("Template was not found.", nameof(templateKey));
        return await RenderAsync(template, model, cancellationToken);
    }

    public async Task<TemplateRenderResult> RenderAsync(EmailTemplate template, IReadOnlyDictionary<string, string> model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(template.Subject);
        var subject = await RenderPartAsync(template.Subject, null);
        var html = await RenderPartAsync(template.HtmlBody, HtmlEncoder.Default);
        var text = await RenderPartAsync(template.TextBody, null);
        return RenderedEmail.Create(subject!, html, text);

        async Task<string?> RenderPartAsync(string? content, TextEncoder? encoder)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (content is null) return null;
            if (!parser.TryParse(content, out var parsed, out var parseError))
                throw new ArgumentException($"Invalid template: {parseError}");
            var context = new TemplateContext(options);
            foreach (var entry in model) context.SetValue(entry.Key, entry.Value);
            try
            {
                var result = encoder is null ? await parsed.RenderAsync(context) : await parsed.RenderAsync(context, encoder);
                cancellationToken.ThrowIfCancellationRequested();
                return result;
            }
            catch (Exception error) when (error is InvalidOperationException or FluidException)
            {
                throw new ArgumentException($"Could not render template: {error.Message}", error);
            }
        }
    }
}
