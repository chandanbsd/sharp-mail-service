using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using Fluid;
using SharpMail.Data.Models;
using SharpMail.Renderer.Liquid.Rendering;
using SharpMail.Templates;
using SharpMail.Templates.Interfaces;
using SharpMail.Templates.Models;

namespace SharpMail.Renderer.Liquid.Services;

public sealed class LiquidEmailRenderer(
    IEmailTemplateSource? source = null) : ITemplateRenderer
{
    private readonly FluidParser parser = new();
    private readonly TemplateOptions options = new TemplateOptionsBuilder().WithStrictVariables(true)
        .WithStrictFilters(true).WithMaxSteps(100_000)
        .AddValueConverter(value => value is SensitiveValue secret ? new SensitiveFluidValue(secret) : null).Build();

    public async Task<TemplateRenderResult> RenderAsync(string templateKey, IReadOnlyDictionary<string, object?> model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (source is null) throw new InvalidOperationException("Register a template source to render by key, or supply EmailTemplate content.");
        var template = await source.GetAsync(templateKey, cancellationToken)
            ?? throw new ArgumentException("Template was not found.", nameof(templateKey));
        return await RenderAsync(template, model, cancellationToken);
    }

    public async Task<TemplateRenderResult> RenderAsync(EmailTemplate template, IReadOnlyDictionary<string, object?> model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(template.Subject);
        var converted = ModelConverter.Convert(model, out var hasSensitive);
        var parts = new[] { Parse(template.Subject, null), Parse(template.HtmlBody, HtmlEncoder.Default), Parse(template.TextBody, null) };

        // The content to send reveals secrets. The copy to store is rendered again with the placeholder in their place.
        string?[] real;
        using (SensitiveRendering.Reveal())
            real = await RenderPartsAsync(parts, converted, cancellationToken);
        RedactedContent? redacted = null;
        if (hasSensitive)
        {
            using var hiddenScope = SensitiveRendering.Hide();
            var hidden = await RenderPartsAsync(parts, converted, cancellationToken);
            redacted = new RedactedContent(hidden[0]!, hidden[1], hidden[2]);
        }

        return RenderedEmail.Create(real[0]!, real[1], real[2], redacted);
    }

    // Parsing is the costly part of rendering a stored template, so parsed templates are kept by their text.
    // The cache is emptied when it grows large, which only costs a re-parse.
    private const int MaxCachedTemplates = 512;
    private readonly ConcurrentDictionary<string, IFluidTemplate> parsed = new();

    private (IFluidTemplate Template, TextEncoder? Encoder)? Parse(string? content, TextEncoder? encoder)
    {
        if (content is null) return null;
        if (parsed.TryGetValue(content, out var cached)) return (cached, encoder);
        if (!parser.TryParse(content, out var template, out var parseError))
            throw new ArgumentException($"Invalid template: {parseError}");
        if (parsed.Count >= MaxCachedTemplates) parsed.Clear();
        parsed[content] = template;
        return (template, encoder);
    }

    private async Task<string?[]> RenderPartsAsync((IFluidTemplate Template, TextEncoder? Encoder)?[] parts,
        Dictionary<string, object?> model, CancellationToken cancellationToken)
    {
        var results = new string?[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (parts[index] is not var (template, encoder)) continue;
            var context = new TemplateContext(options);
            foreach (var entry in model) context.SetValue(entry.Key, entry.Value!);
            try
            {
                results[index] = encoder is null ? await template.RenderAsync(context) : await template.RenderAsync(context, encoder);
            }
            catch (Exception error) when (error is InvalidOperationException or FluidException)
            {
                throw new ArgumentException($"Could not render template: {error.Message}", error);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        return results;
    }
}
