using Azure.Storage.Blobs;
using Microsoft.Azure.Cosmos;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharpMail.Context.AzureBlobStorage.Extensions;
using SharpMail.Context.AzureCosmosDb.Extensions;
using SharpMail.Context.AzureSqlServer;
using SharpMail.Context.AzureSqlServer.Extensions;
using SharpMail.Data.Interfaces;

namespace SharpMail.Tests.Stores;

/// <summary>
/// Builds real audit stores from environment variables. A store whose variable is unset is skipped.
/// SHARPMAIL_TEST_SQL: server connection string. SHARPMAIL_TEST_BLOB: storage connection string.
/// SHARPMAIL_TEST_COSMOS: emulator endpoint, with SHARPMAIL_TEST_COSMOS_KEY as an optional key.
/// </summary>
internal static class StoreEnvironment
{
    private const string EmulatorKey = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";

    private static readonly Lazy<Task<IEmailAuditDataContext?>> Sql = new(CreateSqlAsync);
    private static readonly Lazy<Task<IEmailAuditDataContext?>> Blob = new(CreateBlobAsync);
    private static readonly Lazy<Task<IEmailAuditDataContext?>> Cosmos = new(CreateCosmosAsync);

    public static Task<IEmailAuditDataContext?> SqlAsync() => Sql.Value;

    public static Task<IEmailAuditDataContext?> BlobAsync() => Blob.Value;

    public static Task<IEmailAuditDataContext?> CosmosAsync() => Cosmos.Value;

    private static async Task<IEmailAuditDataContext?> CreateSqlAsync()
    {
        if (Environment.GetEnvironmentVariable("SHARPMAIL_TEST_SQL") is not { Length: > 0 } server) return null;
        var database = "sharpmail_" + Guid.NewGuid().ToString("N");
        await using (var connection = new SqlConnection(server))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{database}]";
            await command.ExecuteNonQueryAsync();
        }

        var connectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = database }.ConnectionString;
        var services = new ServiceCollection().AddSqlEmailAudit(connectionString);
        var provider = services.BuildServiceProvider();
        await using (var context = await provider.GetRequiredService<IDbContextFactory<EmailAuditContext>>().CreateDbContextAsync())
        {
            await context.Database.MigrateAsync();
        }

        return provider.GetRequiredService<IEmailAuditDataContext>();
    }

    private static async Task<IEmailAuditDataContext?> CreateBlobAsync()
    {
        if (Environment.GetEnvironmentVariable("SHARPMAIL_TEST_BLOB") is not { Length: > 0 } connection) return null;
        var container = new BlobContainerClient(connection, "sharpmail-" + Guid.NewGuid().ToString("N"));
        await container.CreateIfNotExistsAsync();
        return new ServiceCollection().AddBlobEmailAudit(container).BuildServiceProvider().GetRequiredService<IEmailAuditDataContext>();
    }

    private static async Task<IEmailAuditDataContext?> CreateCosmosAsync()
    {
        if (Environment.GetEnvironmentVariable("SHARPMAIL_TEST_COSMOS") is not { Length: > 0 } endpoint) return null;
        var key = Environment.GetEnvironmentVariable("SHARPMAIL_TEST_COSMOS_KEY") is { Length: > 0 } supplied ? supplied : EmulatorKey;
        var client = new CosmosClient(endpoint, key, new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway,
            LimitToEndpoint = true,
            HttpClientFactory = () => new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true })
        });
        var database = (await client.CreateDatabaseIfNotExistsAsync("sharpmail-tests")).Database;
        var container = (await database.CreateContainerIfNotExistsAsync("attempts-" + Guid.NewGuid().ToString("N"), "/attemptId")).Container;
        return new ServiceCollection().AddCosmosEmailAudit(container).BuildServiceProvider().GetRequiredService<IEmailAuditDataContext>();
    }
}
