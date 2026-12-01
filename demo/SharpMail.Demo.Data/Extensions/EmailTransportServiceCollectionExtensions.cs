using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharpMail.Core.Extensions;
using SharpMail.Demo.Data.EmailTransport;

namespace SharpMail.Demo.Data.Extensions;

public static class EmailTransportServiceCollectionExtensions
{
    public static IServiceCollection AddMailpitEmailTransport(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        if (!Uri.TryCreate(configuration["Mailpit:SmtpEndpoint"], UriKind.Absolute, out var smtpEndpoint) ||
            smtpEndpoint.Scheme != "tcp" || string.IsNullOrEmpty(smtpEndpoint.Host) || smtpEndpoint.Port <= 0)
        {
            throw new InvalidOperationException("Set Mailpit:SmtpEndpoint to the local Mailpit TCP endpoint with an explicit port.");
        }

        services.AddSingleton(new MailpitSmtpEndpoint(smtpEndpoint.Host, smtpEndpoint.Port));

        // Register the application's sender adapter. SharpMail supplies the submission and audit services.
        return services.AddSharpMail<MailpitEmailSender>();
    }
}
