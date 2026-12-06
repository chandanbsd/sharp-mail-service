# SharpMail

SharpMail records the finalized message before invoking an application's mailer and lets support retrieve the exact attempt later. An attempt includes the sender, reply-to, ordered To/Cc/Bcc lists, subject, both supplied bodies, correlation ID, UTC timestamps, SDK outcome, and recipient delivery history. The [architecture guide](baseline/docs/architecture/README.md) explains the lifecycle.

## Library structure

| Package | Responsibility |
|---|---|
| SharpMail.Data | Message and audit records, delivery identity, serialization, and the storage contract. |
| SharpMail.Core | Submission, lookup, delivery recording, and host-facing sender and renderer interfaces. Depends on Data. |
| SharpMail.Context.AzureBlobStorage | Azure Blob Storage persistence. Depends on Data. |
| SharpMail.Context.AzureCosmosDb | Cosmos DB persistence. Depends on Data. |
| SharpMail.Context.AzureSqlServer | EF Core context, migrations, and Azure SQL persistence. Depends on Data. |
| SharpMail.Renderer.Liquid | Liquid rendering and template registration. Implements the Core renderer interface. |

Name operation inputs with an `Input` suffix and returned models with a `Result` suffix. For example, `EmailSendResult` reports what the SDK adapter observed, and `EmailSubmissionResult` includes the audited submission and its persistence status. Storage units live in `Entities` namespaces. Blob payloads use the shared audit entities directly. SQL maps table entities, and Cosmos wraps the shared payloads in documents carrying the item and partition keys.

Place each primary constructor parameter on its own line, starting on the line after the opening parenthesis. Use one named type per file and match its namespace to its project and folder. The build enforces C# style through SDK analyzers, EditorConfig, and the one-type-per-file analyzer. Run `dotnet format --verify-no-changes` to check formatting.

## What is an attempt?

An attempt is one intentional submission of a finalized email to the mailer. SharpMail allocates an attempt ID so a support ticket can point to that exact message, even if submission fails. Calling submit again with the same ID and content returns the recorded result. Deliberately sending another copy uses a new ID. Both copies can share the application's correlation ID, such as an order number. Later delivery or bounce events belong to the original submission.

Inject `IEmailSubmissionService` to allocate an ID and submit, and `IEmailAuditService` to retrieve the record or append delivery events. Both live under `SharpMail.Core.Services.Interfaces`, alongside the sender and renderer interfaces. Storage providers implement `SharpMail.Data.Interfaces.IEmailAuditDataContext`. Custom exceptions live in `SharpMail.Core.Exceptions`, data contracts in the owning project's `Models` namespace, and DI extension methods in each package's `Extensions` namespace.

## Run the end-to-end demo

The [demo guide](demo/README.md) follows an order receipt through an ASP.NET Core Web API controller, the business workflow, and one of the three SharpMail audit sinks. It includes runnable HTTP requests and a walkthrough that verifies the same behavior against Azure SQL, Azure Blob Storage, and Cosmos DB.

Run the demo from the repository root with .NET SDK 11, Aspire CLI 17, and Podman running.

```sh
ASPIRE_CONTAINER_RUNTIME=podman aspire run
```

Once the three APIs are ready, run `dotnet run demo/Walkthrough.cs --` from another terminal.

## Integrate in a host

Reference the core library and one context package. Implement `IEmailSender` using your SDK, assign a transport name scoped to the provider account, then register it with `AddSharpMail<TSender>()`. The adapter receives the attempt ID and finalized message. Return an `EmailSendResult` and, if available, a provider message ID. The optional Liquid package provides `AddLiquidEmailTemplates()`, which reads from `AddFileEmailTemplateSource(rootDirectory)` or any `IEmailTemplateSource`; any renderer that produces `TemplateRenderResult` can feed the same submission service.

| Store registration | Host provisioning |
|---|---|
| AddSqlEmailAudit(connectionString) | Apply the included EF Core migrations using EmailAuditContext. The package uses an independent context with ambient enlistment disabled. |
| AddBlobEmailAudit(containerClient) | Supply an existing blob container. Snapshot, outcome, event and provider-ID lookup blobs have distinct keys. |
| AddCosmosEmailAudit(container) | Supply an existing container partitioned by /attemptId. Events and the attempt share a partition. The serialized attempt must fit the Cosmos item limit. |

The demo provisions the resources on startup. The SQL provider stores the complete versioned attempt as JSON in an EF-mapped row, with indexed transport and provider ID and separately keyed delivery rows. Recipient role and position identify the original recipient even when an address occurs more than once. All named audit volumes persist across normal Aspire stops. SharpMail sets no expiry and exposes no delete API.

## Submission semantics

- A storage error before the initial commit prevents the adapter call. An uncertain write can leave a Pending record. Reuse the same attempt ID for inspection.
- An exact repeat returns the recorded attempt. Equality includes sender and display names, reply-to, ordered recipient lists, subject, and both bodies. A changed correlation ID alone leaves the original correlation ID intact. Changed message values return a conflict.
- A successful call records Accepted and its UTC acceptance time. An exception or SDK rejection records Failed and a diagnostic code. A timeout can still leave the remote outcome uncertain.
- If the completion write fails, the caller receives the observed SDK outcome with `OutcomePersisted=false`; the demo returns HTTP 503. A later lookup may still be Pending. An intentional resend requires a new attempt ID. SharpMail performs no automatic resubmission.
- An authenticated host callback can supply a delivery event independently of SDK completion. A stable event ID and recipient position deduplicate repeat notifications. Use the echoed attempt ID for early callbacks; provider-ID lookup becomes available when the mapping has been stored.

Build the solution with `dotnet build`. The six library projects under `src` produce NuGet packages with `dotnet pack -c Release`. The demo API and Aspire AppHost consume these projects directly.
