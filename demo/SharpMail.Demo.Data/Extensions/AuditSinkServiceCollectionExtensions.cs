using Azure.Storage;
using Azure.Storage.Blobs;
using Microsoft.Azure.Cosmos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharpMail.Context.AzureBlobStorage.Extensions;
using SharpMail.Context.AzureCosmosDb.Extensions;
using SharpMail.Context.AzureSqlServer;
using SharpMail.Context.AzureSqlServer.Extensions;
using SharpMail.Demo.Data.EmailAudit;

namespace SharpMail.Demo.Data.Extensions;

public static class AuditSinkServiceCollectionExtensions
{
    private const string BlobAccountName = "sharpmail";
    private const string BlobContainerName = "email-audit";
    private const string CosmosDatabaseName = "SharpMail";
    private const string CosmosContainerName = "attempts";

    public static IServiceCollection AddDemoAuditSink(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        // Select one audit sink for the host. The same SharpMail workflow runs against each provider.
        var sinkName = configuration["EmailAudit:Sink"];
        var provisionSink = sinkName switch
        {
            "sql" => RegisterSqlSink(services, configuration),
            "blobs" => RegisterBlobSink(services, configuration),
            "cosmos" when isDevelopment => RegisterCosmosSink(services, configuration),
            "cosmos" => throw new InvalidOperationException("The Cosmos emulator sink requires the Development environment."),
            _ => throw new InvalidOperationException("Set EmailAudit:Sink to sql, blobs, or cosmos.")
        };

        // Startup provisioning is for the local demo. A deployed host can provision these resources separately.
        return services.AddHostedService(serviceProvider => new AuditSinkInitializer(
            sinkName,
            cancellationToken => provisionSink(serviceProvider, cancellationToken),
            serviceProvider.GetRequiredService<ILogger<AuditSinkInitializer>>()));
    }

    private static Func<IServiceProvider, CancellationToken, Task> RegisterSqlSink(
        IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = RequireSetting(configuration, "ConnectionStrings:SharpMail");
        services.AddSqlEmailAudit(connectionString);

        // The sink ships with EF Core migrations for the audit tables.
        return async (serviceProvider, cancellationToken) =>
        {
            var contextFactory = serviceProvider.GetRequiredService<IDbContextFactory<EmailAuditContext>>();
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
        };
    }

    private static Func<IServiceProvider, CancellationToken, Task> RegisterBlobSink(
        IServiceCollection services,
        IConfiguration configuration)
    {
        var blobServiceEndpoint = new Uri(RequireSetting(configuration, "EmailAudit:BlobServiceEndpoint"));
        var emulatorKey = RequireSetting(configuration, "EmailAudit:BlobAccountKey");
        var containerUri = new Uri(blobServiceEndpoint, $"/{BlobAccountName}/{BlobContainerName}");
        var container = new BlobContainerClient(containerUri, new StorageSharedKeyCredential(BlobAccountName, emulatorKey));

        // Supply a container client. SharpMail owns the layout of the audit blobs inside the container.
        services.AddBlobEmailAudit(container);
        return (_, cancellationToken) => container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
    }

    private static Func<IServiceProvider, CancellationToken, Task> RegisterCosmosSink(
        IServiceCollection services,
        IConfiguration configuration)
    {
        var emulatorEndpoint = new Uri(RequireSetting(configuration, "EmailAudit:CosmosEmulatorEndpoint"));
        var clientOptions = new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway,
            LimitToEndpoint = true,
            // Scoped to the configured local emulator in Development. Azure Cosmos DB uses normal TLS validation.
            HttpClientFactory = () => new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (request, _, _, _) =>
                    request.RequestUri?.Authority == emulatorEndpoint.Authority
            })
        };
        var emulatorKey = Convert.ToBase64String("local-emulator"u8);
        var cosmosClient = new CosmosClient(emulatorEndpoint.AbsoluteUri, emulatorKey, clientOptions);
        services.AddSingleton(_ => cosmosClient);

        // The attempt and its events share a partition. Use /attemptId when provisioning the container.
        services.AddCosmosEmailAudit(cosmosClient.GetContainer(CosmosDatabaseName, CosmosContainerName));
        return async (serviceProvider, cancellationToken) =>
        {
            // Resolve the singleton so the host owns the Cosmos client's lifetime.
            var client = serviceProvider.GetRequiredService<CosmosClient>();
            var database = await client.CreateDatabaseIfNotExistsAsync(CosmosDatabaseName, cancellationToken: cancellationToken);
            await database.Database.CreateContainerIfNotExistsAsync(
                CosmosContainerName, "/attemptId", cancellationToken: cancellationToken);
        };
    }

    private static string RequireSetting(IConfiguration configuration, string settingName) =>
        configuration[settingName] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Set the required configuration value '{settingName}'.");
}
