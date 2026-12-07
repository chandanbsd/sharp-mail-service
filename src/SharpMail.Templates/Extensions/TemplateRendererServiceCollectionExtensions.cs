using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpMail.Templates.Interfaces;

namespace SharpMail.Templates.Extensions;

public static class TemplateRendererServiceCollectionExtensions
{
    /// <summary>
    /// For renderer packages. Registers the renderer under its own type and makes it the <see cref="ITemplateRenderer"/>,
    /// unless a second renderer is registered too. Then resolving <see cref="ITemplateRenderer"/> fails with a clear message,
    /// so the host asks for the renderer it means instead of getting whichever was registered first.
    /// </summary>
    public static IServiceCollection AddTemplateRenderer<TRenderer>(this IServiceCollection services, string name, ServiceLifetime lifetime)
        where TRenderer : class, ITemplateRenderer
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        services.TryAdd(new ServiceDescriptor(typeof(TRenderer), typeof(TRenderer), lifetime));
        if (!services.Any(d => d.ServiceType == typeof(RendererRegistration) && d.ImplementationInstance is RendererRegistration r && r.RendererType == typeof(TRenderer)))
            services.AddSingleton(new RendererRegistration(name, typeof(TRenderer)));
        services.TryAdd(new ServiceDescriptor(typeof(ITemplateRenderer), Resolve, lifetime));
        return services;
    }

    private static ITemplateRenderer Resolve(IServiceProvider provider)
    {
        var registrations = provider.GetServices<RendererRegistration>().DistinctBy(r => r.RendererType).ToArray();
        if (registrations.Length > 1)
            throw new InvalidOperationException(
                $"More than one template renderer is registered ({string.Join(", ", registrations.Select(r => r.Name))}), " +
                $"so ITemplateRenderer is ambiguous. Inject the one you mean: {string.Join(" or ", registrations.Select(r => r.RendererType.Name))}.");
        return (ITemplateRenderer)provider.GetRequiredService(registrations[0].RendererType);
    }

    private sealed record RendererRegistration(string Name, Type RendererType);
}
