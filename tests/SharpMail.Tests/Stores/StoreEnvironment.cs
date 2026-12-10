using Azure.Storage.Blobs;
using Microsoft.Azure.Cosmos;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharpMail.Data.Interfaces;
using SharpMail.Store.AzureBlobStorage.Extensions;
using SharpMail.Store.AzureCosmosDb.Extensions;
using SharpMail.Store.AzureSqlServer;
using SharpMail.Store.AzureSqlServer.Extensions;

namespace SharpMail.Tests.Stores;

/// <summary>
/// Builds real audit stores from environment variables. A store whose variable is unset is skipped.
/// SHARPMAIL_TEST_SQL: server connection string. SHARPMAIL_TEST_BLOB: storage connection string.
/// SHARPMAIL_TEST_COSMOS: emulator endpoint, with SHARPMAIL_TEST_COSMOS_KEY as an optional key.
/// </summary>
internal static class StoreEnvironment
{
    private const string EmulatorKey = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";

    private static readonly Lazy<Task<IEmailAuditStore?>> Sql = new(CreateSqlAsync);
    private static readonly Lazy<Task<IEmailAuditStore?>> Blob = new(CreateBlobAsync);
    private static readonly Lazy<Task<IEmailAuditStore?>> Cosmos = new(CreateCosmosAsync);
    private static readonly Lazy<Task<Container?>> CosmosContainer = new(CreateCosmosContainerAsync);

    public static Task<IEmailAuditStore?> SqlAsync() => Sql.Value;

    /// <summary>The test database's connection string, available once <see cref="SqlAsync"/> has completed.</summary>
    public static string? SqlConnectionString { get; private set; }

    public static Task<IEmailAuditStore?> BlobAsync() => Blob.Value;

    /// <summary>The test container, available once <see cref="BlobAsync"/> has completed.</summary>
    public static BlobContainerClient? BlobContainer { get; private set; }

    public static Task<IEmailAuditStore?> CosmosAsync() => Cosmos.Value;

    private static async Task<IEmailAuditStore?> CreateSqlAsync()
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
        SqlConnectionString = connectionString;
        var services = new ServiceCollection().AddSqlEmailAudit(connectionString);
        var provider = services.BuildServiceProvider();
        await using (var context = await provider.GetRequiredService<IDbContextFactory<EmailAuditContext>>().CreateDbContextAsync())
        {
            await context.Database.MigrateAsync();
        }

        return provider.GetRequiredService<IEmailAuditStore>();
    }

    private static async Task<IEmailAuditStore?> CreateBlobAsync()
    {
        if (Environment.GetEnvironmentVariable("SHARPMAIL_TEST_BLOB") is not { Length: > 0 } connection) return null;
        var container = new BlobContainerClient(connection, "sharpmail-" + Guid.NewGuid().ToString("N"));
        await container.CreateIfNotExistsAsync();
        BlobContainer = container;
        return new ServiceCollection().AddBlobEmailAudit(container).BuildServiceProvider().GetRequiredService<IEmailAuditStore>();
    }

    private static async Task<IEmailAuditStore?> CreateCosmosAsync() =>
        await CosmosContainer.Value is { } container ? CosmosStore(container) : null;

    public static IEmailAuditStore CosmosStore(Container container) =>
        new ServiceCollection().AddCosmosEmailAudit(container).BuildServiceProvider().GetRequiredService<IEmailAuditStore>();

    /// <summary>The shared test container, optionally reached through a client that runs the given handlers.</summary>
    public static async Task<Container?> CosmosContainerAsync(params RequestHandler[] handlers)
    {
        if (await CosmosContainer.Value is not { } shared) return null;
        return handlers.Length == 0 ? shared : CosmosClientFor(handlers).GetContainer(shared.Database.Id, shared.Id);
    }

    private static CosmosClient CosmosClientFor(params RequestHandler[] handlers)
    {
        var endpoint = Environment.GetEnvironmentVariable("SHARPMAIL_TEST_COSMOS")!;
        var key = Environment.GetEnvironmentVariable("SHARPMAIL_TEST_COSMOS_KEY") is { Length: > 0 } supplied ? supplied : EmulatorKey;
        var options = new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway,
            LimitToEndpoint = true,
            HttpClientFactory = () => new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true })
        };
        foreach (var handler in handlers) options.CustomHandlers.Add(handler);
        return new CosmosClient(endpoint, key, options);
    }

    private static async Task<Container?> CreateCosmosContainerAsync()
    {
        if (Environment.GetEnvironmentVariable("SHARPMAIL_TEST_COSMOS") is not { Length: > 0 }) return null;
        var database = (await CosmosClientFor().CreateDatabaseIfNotExistsAsync("sharpmail-tests")).Database;
        return (await database.CreateContainerIfNotExistsAsync("attempts-" + Guid.NewGuid().ToString("N"), "/attemptId")).Container;
    }
}
