using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Models;
using SharpMail.Templates;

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
    public Task<TemplateRenderResult> RenderAsync(string templateKey, IReadOnlyDictionary<string, string> model,
        CancellationToken cancellationToken = default) => RenderAsync(templateKey, (object)model, cancellationToken);

    public async Task<TemplateRenderResult> RenderAsync(string templateKey, object model,
        CancellationToken cancellationToken = default)
    {
        TemplateKey.Validate(templateKey);
        ArgumentNullException.ThrowIfNull(model);
        var subject = await RenderPartAsync("subject")
            ?? throw new ArgumentException("Template subject was not found.", nameof(templateKey));
        var html = await RenderPartAsync("body.html");
        var text = await RenderPartAsync("body.txt");
        return RenderedEmail.Create(subject, html, text);

        async Task<string?> RenderPartAsync(string name)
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
}
