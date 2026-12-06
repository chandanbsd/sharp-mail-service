using SharpMail.Data.Interfaces;

namespace SharpMail.Tests.Stores;

public sealed class BlobStoreTests : AuditStoreContract
{
    protected override Task<IEmailAuditDataContext?> CreateStoreAsync() => StoreEnvironment.BlobAsync();
}
