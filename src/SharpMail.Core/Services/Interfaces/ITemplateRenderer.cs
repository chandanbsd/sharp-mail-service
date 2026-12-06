using SharpMail.Data.Models;

namespace SharpMail.Core.Services.Interfaces;

public interface ITemplateRenderer
{
    /// <summary>
    /// Renders a template. Values in the model can be strings, numbers, nested dictionaries, lists, or secrets marked
    /// with <see cref="Sensitive.Value"/>. A result that holds secrets also carries the copy to store.
    /// </summary>
    Task<TemplateRenderResult> RenderAsync(string templateKey, IReadOnlyDictionary<string, object?> model,
        CancellationToken cancellationToken);
}
