namespace SharpMail.Core.Services.Interfaces;

public static class TemplateRendererExtensions
{
    /// <summary>Renders a template whose model is plain text values.</summary>
    public static Task<SharpMail.Data.Models.TemplateRenderResult> RenderAsync(this ITemplateRenderer renderer, string templateKey,
        IReadOnlyDictionary<string, string> model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(model);
        return renderer.RenderAsync(templateKey, model.ToDictionary(e => e.Key, e => (object?)e.Value), cancellationToken);
    }
}
