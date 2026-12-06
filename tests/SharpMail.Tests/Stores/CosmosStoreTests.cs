using SharpMail.Data.Interfaces;

namespace SharpMail.Tests.Stores;

public sealed class CosmosStoreTests : AuditStoreContract
{
    protected override Task<IEmailAuditDataContext?> CreateStoreAsync() => StoreEnvironment.CosmosAsync();
}
