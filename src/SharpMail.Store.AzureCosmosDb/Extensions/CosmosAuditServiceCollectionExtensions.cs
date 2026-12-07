using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;
using SharpMail.Data.Extensions;
using SharpMail.Data.Interfaces;
using SharpMail.Store.AzureCosmosDb.Stores;

namespace SharpMail.Store.AzureCosmosDb.Extensions;

public static class CosmosAuditServiceCollectionExtensions
{
    public static IServiceCollection AddCosmosEmailAudit(this IServiceCollection services, Container container)
    {
        services.EnsureNoAuditStore();
        return services.AddSingleton<IEmailAuditStore>(new CosmosDbAuditStore(container));
    }
}
