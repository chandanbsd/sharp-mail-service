# File map
covers: finding the runtime, storage adapters, demo and repository guidance

## Folders

| Path | What it holds | Explained in |
|---|---|---|
| `src/SharpMail.Core/` | Submission and lookup services, host interfaces and registration | [Architecture](../architecture/README.md) |
| `src/SharpMail.Core/Templates/` | Embedded HTML and plain-text whitelist headers | [Redirect a submission](../course/04-redirect.md) |
| `src/SharpMail.Data/` | Shared audit entities, validation and persistence contract | [History](../course/03-history.md) |
| `src/SharpMail.Store.AzureSqlServer/` | EF Core mappings, SQL persistence and migrations | [Architecture](../architecture/README.md) |
| `src/SharpMail.Store.AzureBlobStorage/` | One conditionally written blob per attempt | [Architecture](../architecture/README.md) |
| `src/SharpMail.Store.AzureCosmosDb/` | Partitioned documents and cross-partition provider lookup | [Architecture](../architecture/README.md) |
| `src/SharpMail.Renderer.Liquid/` | Liquid rendering from source adapters or supplied content | [Receipt preview](../course/01-preview.md) |
| `src/SharpMail.Templates/` | Content/source contracts and key/result validation | [Rendering walkthrough](../course/01-preview.md) |
| `src/SharpMail.Templates.Files/` | Liquid files under a host root | [Rendering walkthrough](../course/01-preview.md) |
| `src/SharpMail.Templates.Sql/` | Parameterized template reads and SQL Server schema | [Rendering walkthrough](../course/01-preview.md) |
| `src/SharpMail.Templates.AzureBlobStorage/` | JSON template blob reads | [Rendering walkthrough](../course/01-preview.md) |
| `src/SharpMail.Templates.AzureCosmosDb/` | Partitioned JSON template item reads | [Rendering walkthrough](../course/01-preview.md) |
| `src/SharpMail.Renderer.Razor/` | MVC compiled-view rendering and registration | [Rendering walkthrough](../course/01-preview.md) |
| `tests/SharpMail.Rendering.Templates/` | Compiled Razor sample views | [Rendering walkthrough](../course/01-preview.md) |
| `tests/SharpMail.Rendering.Verification/` | Executable verification using files, SQLite and SDK mocks | [Deployment](../deploy/README.md) |
| `demo/` | Scripted walkthrough and shared demo build settings | [Submission](../course/02-submit.md) |
| `demo/SharpMail.Demo.Api/` | HTTP controllers and service registration | [Features](../features/README.md) |
| `demo/SharpMail.Demo.Api/Messaging/` | Service Bus publisher and hosted listener | [Observe recorded state](../course/05-observe-state.md) |
| `demo/SharpMail.Demo.Business/` | Receipt workflow, templates and state event contract | [Observe recorded state](../course/05-observe-state.md) |
| `demo/SharpMail.Demo.Data/` | Store initialization and Mailpit SMTP adapter | [Deployment](../deploy/README.md) |
| `demo/SharpMail.AppHost/` | Aspire topology, configuration and launch profiles | [Deployment](../deploy/README.md) |
| `reviews/` | Dated engineering reviews | [Changelog](../../../CHANGELOG.md) |
| `tests/SharpMail.Tests/` | Behavior tests, including the shared contract every store runs | [Deployment](../deploy/README.md) |
| `tests/packages/` | Installs the built packages into a fresh consumer | [Deployment](../deploy/README.md) |
| `.github/workflows/` | Baseline, test, rendering and release workflows | [Deployment](../deploy/README.md) |
| `.agents/skills/` | Repository baseline workflows | [Baseline](../../baseline.md) |
| `baseline/` | Standards, decisions, documentation and checks | [Baseline](../../baseline.md) |
