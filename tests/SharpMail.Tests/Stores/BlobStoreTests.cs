using SharpMail.Data.Interfaces;

namespace SharpMail.Tests.Stores;

public sealed class BlobStoreTests : AuditStoreContract
{
    protected override Task<IEmailAuditStore?> CreateStoreAsync() => StoreEnvironment.BlobAsync();
}
