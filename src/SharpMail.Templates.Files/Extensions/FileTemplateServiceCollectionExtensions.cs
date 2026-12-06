using Microsoft.Extensions.DependencyInjection;
using SharpMail.Templates.Files.Services;
using SharpMail.Templates.Interfaces;

namespace SharpMail.Templates.Files.Extensions;

public static class FileTemplateServiceCollectionExtensions
{
    /// <summary>Reads templates from folders under <paramref name="rootDirectory"/>, one folder per template key.</summary>
    public static IServiceCollection AddFileEmailTemplateSource(this IServiceCollection services, string rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton<IEmailTemplateSource>(new FileEmailTemplateSource(rootDirectory));
    }
}
