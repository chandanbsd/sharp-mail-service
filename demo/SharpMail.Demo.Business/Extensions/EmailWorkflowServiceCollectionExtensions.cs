using Microsoft.Extensions.DependencyInjection;
using SharpMail.Demo.Business.Services;
using SharpMail.Renderer.Liquid.Extensions;
using SharpMail.Templates.Files.Extensions;

namespace SharpMail.Demo.Business.Extensions;

public static class EmailWorkflowServiceCollectionExtensions
{
    public static IServiceCollection AddAuditedEmailWorkflow(this IServiceCollection services)
    {
        // Liquid is optional. Any renderer that produces a subject and body can feed the same workflow.
        var templateDirectory = Path.Combine(AppContext.BaseDirectory, "EmailTemplates");
        services.AddFileEmailTemplateSource(templateDirectory).AddLiquidEmailTemplates();
        return services.AddScoped<AuditedEmailWorkflow>();
    }
}
