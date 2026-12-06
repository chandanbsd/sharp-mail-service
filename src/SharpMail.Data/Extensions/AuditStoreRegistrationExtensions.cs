using Microsoft.Extensions.DependencyInjection;
using SharpMail.Data.Interfaces;

namespace SharpMail.Data.Extensions;

public static class AuditStoreRegistrationExtensions
{
    /// <summary>For store packages. Fails with a clear message when a second audit store is registered, instead of letting one win silently.</summary>
    public static void EnsureNoAuditStore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(d => d.ServiceType == typeof(IEmailAuditDataContext)))
            throw new InvalidOperationException("An audit store is already registered. Register exactly one of the SQL Server, Blob Storage or Cosmos DB stores.");
    }
}
