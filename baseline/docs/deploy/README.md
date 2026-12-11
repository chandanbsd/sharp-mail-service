# Run the local demo
covers: building and operating the Aspire demo with three independent audit stores

## Topology

```mermaid
flowchart LR
  AppHost --> SQLAPI --> SQL
  AppHost --> BlobAPI --> Azurite
  AppHost --> CosmosAPI --> Emulator
  SQLAPI & BlobAPI & CosmosAPI --> Mailpit
  SQLAPI & BlobAPI & CosmosAPI <-->|Optional| Bus[Azure Service Bus namespace]
```

## Environments

The local AppHost builds three copies of the API. Each exposes an OpenAPI document at `/openapi/v1.json` on localhost. SQL uses port 18081, Blob 18082 and Cosmos 18083. Mailpit's inbox uses 18025. GitHub Actions runs the baseline check and rendering verification on Ubuntu.

## Configuration and secrets

| Name | Purpose | Source and default | Secret |
|---|---|---|---|
| `SharpMail__RecipientWhitelist__Mode` | `Off` or `Redirect` | Required, no default. The AppHost sets `Off`. | No |
| `SharpMail__RecipientWhitelist__Addresses__0` | First redirect address. Use consecutive indexes for more. | Required when the mode is `Redirect` | No |
| `SharpMail__RecipientWhitelist__HeaderTemplateDirectory` | Directory containing optional HTML and text Liquid headers | Optional host setting. Missing files use embedded headers. | No |
| `SharpMail__FingerprintKey` | Keys the fingerprint of messages that hold redacted secrets | Required to send such messages | Yes |
| `SharpMail__PreviousFingerprintKeys__0` | A retired key, kept while attempts made with it might be retried | Optional | Yes |
| EmailAudit__Sink | Selects sql, blobs or cosmos | AppHost per API, required | No |
| Mailpit__SmtpEndpoint | Local SMTP endpoint | AppHost service discovery, required | No |
| `ConnectionStrings__EmailStateBus` | Namespace connection for state publication and listening | Optional AppHost secret, omitted by default | Yes |
| ConnectionStrings__SharpMail | SQL connection | Aspire database reference for SQL | Yes |
| EmailAudit__BlobServiceEndpoint or EmailAudit__CosmosEmulatorEndpoint | Blob or Cosmos URL | AppHost endpoint for that store | No |
| EmailAudit__BlobAccountKey | Azurite account key | AppHost for Blob | Yes |
| AZURITE_ACCOUNTS | Defines emulator account | AppHost for Azurite | Contains key |
| MP_SMTP_ALLOWED_RECIPIENTS | Limits capture to demo.invalid recipients | AppHost for Mailpit | No |
| MP_SMTP_DISABLE_RDNS | Disables reverse DNS | AppHost sets true | No |
| ASPIRE_CONTAINER_RUNTIME | Selects local container runtime | Set to podman for the documented launch | No |

## Pipeline

```mermaid
flowchart LR
  PR[Pull request or push] --> Checkout
  Checkout --> Tools[Python and Mermaid CLI] --> Check[Baseline check]
  Checkout --> SDK[.NET SDK] --> Build[Release build] --> Publish[Publish verification app]
  Publish --> Sources[Reject cshtml source files] --> Verify[Run published verification]
```

The baseline workflow validates documentation on pull requests and pushes to main or master. The rendering workflow runs on pull requests and pushes to main; it builds the solution, publishes the verification application to a temporary directory, rejects any `.cshtml` files there, and executes the published DLL. Blob and Cosmos cases mock SDK responses; SQL uses SQLite. This does not verify live Azure resources.

`dotnet build SharpMail.slnx --no-restore --configuration Release -m:1` ran on d7c4de3: zero warnings and errors. `dotnet run --project tests/SharpMail.Rendering.Verification --configuration Release --no-build --no-restore` ran on d7c4de3 with a checkout-local temporary directory: passed. CI publish commands were not run in this documentation stage.

Template sources need host provisioning separate from audit stores. Files use a root directory; SQL needs the `SharpMailTemplates` schema and a connection factory; Blob needs a container client; Cosmos needs a container partitioned by `/templateKey`. Apply `src/SharpMail.Templates.Sql/Schema/SqlServer.sql` to the template database (not run). A Cosmos item for `orders/receipt` uses `id: "orders%2Freceipt"` and `templateKey: "orders/receipt"`. Clients and credentials are host-supplied; these packages add no configuration keys. Compiled Razor templates ship in application assemblies and change when those assemblies are rebuilt and deployed. Rolling back an application does not restore externally authored template content.

Locally, the API Dockerfile publishes a Debug build and copies its output into the .NET 11 ASP.NET runtime image.

## Deploying and rolling back

1. Start a Podman machine with the .NET 11.0.1xx SDK and Aspire CLI 17 available. `dotnet --version` ran on f5ae361 and returned 11.0.100.
2. To observe state notifications, configure an existing namespace with the `email-state` topic and `demo-listener` subscription. Set `ConnectionStrings__EmailStateBus` in the AppHost environment to a namespace connection string with Send and Listen permissions. Omit it to run the local services alone.
3. From the repository root run `ASPIRE_CONTAINER_RUNTIME=podman aspire run` (not run). The API initializes its own audit store before serving requests.
4. Open the store’s OpenAPI document and Mailpit. To exercise the listener, run `dotnet run demo/Walkthrough.cs -- blobs` (not run) and search all API logs for the receipt attempt ID. To stop an interactive launch, interrupt Aspire. The named audit volumes retain data. Running an older checkout rebuilds the API from that revision. The repository supplies no automated data rollback.

An application that adopts the packages provisions its own store. For SQL, apply the EF Core migrations in `SharpMail.Store.AzureSqlServer` before starting a new package version. The [package README](../../../README.md#before-you-go-to-production) lists what the application's operators own.

## Troubleshooting

| Symptom | Check | Action |
|---|---|---|
| API still starting | Dashboard logs show storage initialization retries | Wait for its database or emulator to become ready. Startup uses a three-minute cancellation window. |
| Attempt missing | Compare the API port with the original submission | Read from the same backend. |
| Message marked Failed | Inspect the stored failure code and SMTP recipient domain | Use the walkthrough's local demo addresses. |
| Message stays Pending or Unknown | Check whether the mail service received it | Resolve the attempt as Accepted or Failed. Do not submit it again under a new ID until you know. |
| Missing state log entry | Check all API instances, namespace permissions, topic and subscription | Inspect publisher and listener errors. Retrieve the audit by ID from the originating API. |
