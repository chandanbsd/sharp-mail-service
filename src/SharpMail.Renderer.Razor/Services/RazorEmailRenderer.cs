using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using SharpMail.Data.Models;
using SharpMail.Templates;
using SharpMail.Templates.Interfaces;

namespace SharpMail.Renderer.Razor.Services;

/// <summary>
/// Renders compiled /EmailTemplates/{key}/subject.cshtml, body.html.cshtml and body.txt.cshtml views.
/// Razor retains its normal HTML encoding: use Html.Raw for expressions in subject/plain-text templates only.
/// Subject is required; either body may be omitted. Views run without an HTTP request or view-start page.
/// </summary>
public sealed class RazorEmailRenderer(
    IRazorViewEngine viewEngine,
    IModelMetadataProvider metadata,
    ITempDataProvider tempDataProvider,
    IServiceProvider services) : ITemplateRenderer
{
    public Task<TemplateRenderResult> RenderAsync(string templateKey, IReadOnlyDictionary<string, object?> model,
        CancellationToken cancellationToken = default) => RenderAsync(templateKey, (object)model, cancellationToken);

    public async Task<TemplateRenderResult> RenderAsync(string templateKey, object model,
        CancellationToken cancellationToken = default)
    {
        TemplateKey.Validate(templateKey);
        ArgumentNullException.ThrowIfNull(model);

        // The content to send reveals secrets marked with Sensitive.Value. Rendering again without revealing them
        // gives the copy to store, which is kept only when it differs.
        string? subject, html, text;
        using (SensitiveRendering.Reveal())
        {
            subject = await RenderPartAsync("subject", templateKey, model, cancellationToken)
                ?? throw new ArgumentException("Template subject was not found.", nameof(templateKey));
            html = await RenderPartAsync("body.html", templateKey, model, cancellationToken);
            text = await RenderPartAsync("body.txt", templateKey, model, cancellationToken);
        }

        using var hiddenScope = SensitiveRendering.Hide();
        var hiddenSubject = await RenderPartAsync("subject", templateKey, model, cancellationToken);
        var hiddenHtml = await RenderPartAsync("body.html", templateKey, model, cancellationToken);
        var hiddenText = await RenderPartAsync("body.txt", templateKey, model, cancellationToken);
        return RenderedEmail.Create(subject, html, text, new RedactedContent(hiddenSubject!, hiddenHtml, hiddenText));
    }

    private async Task<string?> RenderPartAsync(string name, string templateKey, object model, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = viewEngine.GetView(null, $"/EmailTemplates/{templateKey}/{name}.cshtml", isMainPage: false);
        if (!result.Success) return null;
        var httpContext = new DefaultHttpContext { RequestServices = services, RequestAborted = cancellationToken };
        var action = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var data = new ViewDataDictionary(metadata, new ModelStateDictionary()) { Model = model };
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var context = new ViewContext(action, result.View, data,
            new TempDataDictionary(httpContext, tempDataProvider), writer, new HtmlHelperOptions());
        await result.View.RenderAsync(context);
        cancellationToken.ThrowIfCancellationRequested();
        return writer.ToString();
    }
}
