using SharpMail.Data.Interfaces;

namespace SharpMail.Tests.Stores;

public sealed class SqlStoreTests : AuditStoreContract
{
    protected override Task<IEmailAuditDataContext?> CreateStoreAsync() => StoreEnvironment.SqlAsync();
}
