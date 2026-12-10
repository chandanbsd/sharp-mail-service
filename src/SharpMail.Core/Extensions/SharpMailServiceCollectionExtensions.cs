using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SharpMail.Core.Options;
using SharpMail.Core.Services;
using SharpMail.Core.Services.Interfaces;

namespace SharpMail.Core.Extensions;

public static class SharpMailServiceCollectionExtensions
{
    /// <summary>
    /// Registers submission and audit services and the sender. Settings bind from the SharpMail configuration
    /// section when the host has one, or from <paramref name="configure"/>. They are validated when the host starts.
    /// </summary>
    public static IServiceCollection AddSharpMail<TSender>(this IServiceCollection services, Action<SharpMailOptions>? configure = null)
        where TSender : class, IEmailSender
    {
        services.AddOptions<SharpMailOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<SharpMailOptions>, SharpMailOptionsSetup>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SharpMailOptions>, SharpMailOptionsValidator>());
        if (configure is not null) services.Configure(configure);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IEmailSender, TSender>();
        services.TryAddScoped<IEmailSubmissionService, EmailSubmissionService>();
        services.TryAddScoped<IEmailAuditService, EmailAuditService>();
        return services;
    }
}
