using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Renderer.Liquid.Services;
using SharpMail.Templates.Files.Services;
using SharpMail.Templates.Interfaces;

namespace SharpMail.Renderer.Liquid.Extensions;

public static class LiquidServiceCollectionExtensions
{
    public static IServiceCollection AddLiquidEmailTemplates(this IServiceCollection services, string rootDirectory) =>
        services.AddLiquidEmailTemplates(new FileEmailTemplateSource(rootDirectory));

    public static IServiceCollection AddLiquidEmailTemplates(this IServiceCollection services, IEmailTemplateSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        services.AddSingleton(source);
        return services.AddLiquidEmailTemplates();
    }

    public static IServiceCollection AddLiquidEmailTemplates(this IServiceCollection services)
    {
        services.AddTransient<LiquidEmailRenderer>();
        services.TryAddTransient<ITemplateRenderer>(provider => provider.GetRequiredService<LiquidEmailRenderer>());
        return services;
    }
}
