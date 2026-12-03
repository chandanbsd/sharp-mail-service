using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Renderer.Razor.Services;

namespace SharpMail.Renderer.Razor.Extensions;

public static class RazorServiceCollectionExtensions
{
    public static IServiceCollection AddRazorEmailTemplates(this IServiceCollection services, params Assembly[] templateAssemblies)
    {
        var mvc = services.AddControllersWithViews();
        foreach (var assembly in templateAssemblies) mvc.AddApplicationPart(assembly);
        services.AddScoped<RazorEmailRenderer>();
        services.TryAddScoped<ITemplateRenderer>(provider => provider.GetRequiredService<RazorEmailRenderer>());
        return services;
    }
}
