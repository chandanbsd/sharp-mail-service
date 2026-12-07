using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpMail.Renderer.Razor.Services;
using SharpMail.Templates.Extensions;

namespace SharpMail.Renderer.Razor.Extensions;

public static class RazorServiceCollectionExtensions
{
    public static IServiceCollection AddRazorEmailTemplates(this IServiceCollection services, params Assembly[] templateAssemblies)
    {
        // Only the view engine is needed, so this works in a worker host as well as a web application.
        var mvc = services.AddMvcCore().AddViews().AddRazorViewEngine();
        services.TryAddSingleton<DiagnosticListener>(_ => new("Microsoft.AspNetCore"));
        services.TryAddSingleton<DiagnosticSource>(provider => provider.GetRequiredService<DiagnosticListener>());
        foreach (var assembly in templateAssemblies) mvc.AddApplicationPart(assembly);
        return services.AddTemplateRenderer<RazorEmailRenderer>("Razor", ServiceLifetime.Scoped);
    }
}
