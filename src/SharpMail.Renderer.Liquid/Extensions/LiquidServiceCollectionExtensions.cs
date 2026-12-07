using Microsoft.Extensions.DependencyInjection;
using SharpMail.Renderer.Liquid.Services;
using SharpMail.Templates.Extensions;
using SharpMail.Templates.Interfaces;

namespace SharpMail.Renderer.Liquid.Extensions;

public static class LiquidServiceCollectionExtensions
{
    /// <summary>Registers the Liquid renderer reading from <paramref name="source"/>.</summary>
    public static IServiceCollection AddLiquidEmailTemplates(this IServiceCollection services, IEmailTemplateSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        services.AddSingleton(source);
        return services.AddLiquidEmailTemplates();
    }

    /// <summary>
    /// Registers the Liquid renderer. It uses an <see cref="IEmailTemplateSource"/> if one is registered, for example
    /// through <c>AddFileEmailTemplateSource</c>, or renders <c>EmailTemplate</c> content the caller supplies.
    /// </summary>
    public static IServiceCollection AddLiquidEmailTemplates(this IServiceCollection services) =>
        services.AddTemplateRenderer<LiquidEmailRenderer>("Liquid", ServiceLifetime.Singleton);
}
