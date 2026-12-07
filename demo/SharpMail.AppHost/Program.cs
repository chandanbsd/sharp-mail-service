var builder = DistributedApplication.CreateBuilder(args);

var azuriteAccountKey = Convert.ToBase64String("sharp-mail-local-emulator-account"u8);

var mailpit = builder.AddContainer("mailpit", "docker.io/axllent/mailpit", "latest")
    .WithEnvironment("MP_SMTP_ALLOWED_RECIPIENTS", "@demo[.]invalid$")
    .WithEnvironment("MP_SMTP_DISABLE_RDNS", "true")
    .WithEndpoint(targetPort: 1025, name: "smtp", scheme: "tcp")
    .WithHttpEndpoint(port: 18025, targetPort: 8025, name: "inbox");

var sqlServer = builder.AddSqlServer("sql")
    .WithImage("mssql/azure-sql-db-server", "latest")
    .WithContainerRuntimeArgs("--restart=on-failure:3")
    .WithDataVolume("sharpmail-azuresql");
var sqlAuditDatabase = sqlServer.AddDatabase("SharpMail");
var azurite = builder.AddContainer("blobs", "mcr.microsoft.com/azure-storage/azurite", "latest")
    .WithArgs("azurite-blob", "--blobHost", "0.0.0.0", "--location", "/data", "--disableProductStyleUrl", "--skipApiVersionCheck")
    .WithEnvironment("AZURITE_ACCOUNTS", $"sharpmail:{azuriteAccountKey}")
    .WithVolume("sharpmail-blobs", "/data")
    .WithHttpEndpoint(targetPort: 10000, name: "blob");

var cosmosEmulator = builder.AddContainer("cosmos", "mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator", "vnext-latest")
    .WithArgs("--protocol", "https")
    .WithVolume("sharpmail-cosmos", "/data")
    .WithHttpsEndpoint(targetPort: 8081, name: "gateway");

var emailStateBus = string.IsNullOrWhiteSpace(builder.Configuration["ConnectionStrings:EmailStateBus"])
    ? null : builder.AddConnectionString("EmailStateBus");

// Run the same API against three independent audit stores so clients can repeat the same workflow.
AddDemoApi("sql", 18081)
    .WithReference(sqlAuditDatabase)
    .WaitFor(sqlAuditDatabase);
AddDemoApi("blobs", 18082)
    .WithEnvironment("EmailAudit__BlobServiceEndpoint", azurite.GetEndpoint("blob"))
    .WithEnvironment("EmailAudit__BlobAccountKey", azuriteAccountKey)
    .WaitFor(azurite);
AddDemoApi("cosmos", 18083)
    .WithEnvironment("EmailAudit__CosmosEmulatorEndpoint", cosmosEmulator.GetEndpoint("gateway"))
    .WaitFor(cosmosEmulator);

builder.Build().Run();

IResourceBuilder<ContainerResource> AddDemoApi(string auditSink, int hostPort)
{
    var api = builder.AddDockerfile($"api-{auditSink}", "../..", "demo/SharpMail.Demo.Api/Dockerfile")
        .WithHttpEndpoint(port: hostPort, targetPort: 8080)
        .WithHttpHealthCheck("/")
        .WithUrlForEndpoint("http", _ => new() { Url = "/openapi/v1.json", DisplayText = "OpenAPI document" })
        .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
        .WithEnvironment("EmailAudit__Sink", auditSink)
        .WithEnvironment("SharpMail__RecipientWhitelist__Mode", "Off")
        .WithEnvironment("SharpMail__FingerprintKey", "demo-only-fingerprint-key-do-not-reuse")
        .WithEnvironment("Mailpit__SmtpEndpoint", mailpit.GetEndpoint("smtp"))
        .WaitFor(mailpit);
    if (emailStateBus is not null) api.WithReference(emailStateBus);
    return api;
}
