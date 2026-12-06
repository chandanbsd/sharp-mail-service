using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using SharpMail.Data.Extensions;
using SharpMail.Data.Interfaces;
using SharpMail.Store.AzureBlobStorage.Stores;

namespace SharpMail.Store.AzureBlobStorage.Extensions;

public static class BlobAuditServiceCollectionExtensions
{
    public static IServiceCollection AddBlobEmailAudit(this IServiceCollection services, BlobContainerClient container)
    {
        services.EnsureNoAuditStore();
        return services.AddSingleton<IEmailAuditStore>(new BlobStorageAuditStore(container));
    }
}
