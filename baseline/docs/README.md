# SharpMail
covers: building the libraries, running the local demo and finding the audit documentation

## What this is

SharpMail records a finalized email before handing it to an application's sender. A support engineer can retrieve the message, its SDK outcome and recipient history by attempt ID. Optional Liquid and compiled Razor renderers produce final content before submission; Liquid can read files, SQL, Blob or Cosmos templates.

```mermaid
flowchart LR
  Host --> Core[SharpMail Core]
  Core --> Store[Audit store]
  Core --> Sender[Host adapter]
  Sender --> Mail[Mail service]
```

## Prerequisites

Install the .NET 11.0.100 SDK or a compatible 11.0.1xx patch. The local demo also uses Aspire CLI 17 and a running Podman machine. The SDK reported 11.0.100 on f5ae361. [SDK downloads](https://dotnet.microsoft.com/download/dotnet/11.0) · [Aspire setup](https://aspire.dev/get-started/install-cli/) · [Podman installation](https://podman.io/docs/installation)

## Get it running

1. Clone with `git clone git@github.com:chandanbsd/sharp-mail-service.git` (not run), then enter the checkout with `cd sharp-mail-service` (not run).
2. Build with `dotnet build` (not run with restore). Using existing restored dependencies, `dotnet build SharpMail.slnx --no-restore --configuration Release -m:1` ran on d7c4de3 with zero warnings and errors.
3. Launch from the root with `ASPIRE_CONTAINER_RUNTIME=podman aspire run` (not run). Wait for the store and API to become ready in the dashboard.
4. Open `http://localhost:18081/openapi/v1.json`. Use POST /attempt-ids and copy the ID into the PUT /attempts/{id} receipt example. Read the same ID with GET /attempts/{id}.
5. With the demo running, `dotnet run demo/Walkthrough.cs -- sql` exercises the local SQL API (not run). It checks preview, repeats, conflicts, callbacks, SDK rejection and concurrent submissions.

To verify rendering without running the demo, use `dotnet run --project tests/SharpMail.Rendering.Verification --configuration Release --no-build --no-restore` after the Release build. It ran on d7c4de3 with a checkout-local temporary directory and passed file, SQLite, Blob/Cosmos SDK mock, Liquid, compiled Razor and final-content submission checks. See the [rendering walkthrough](course/01-preview.md) for host registration and template layouts.

For optional Service Bus setup and the expected listener output, see [Deployment](deploy/README.md) and [Email state notifications](features/state-notifications.md).

## Repo map

| Folder | Start here |
|---|---|
| src/ | [Architecture](architecture/README.md) shows how the library packages interact. |
| demo/ | [Deployment](deploy/README.md) explains the Aspire host and the three APIs. |
| baseline/docs/ | Follow the [course](course/README.md) or browse [features](features/README.md), the [glossary](reference/glossary.md) and the [file map](reference/file-map.md). |

## Configuration

| Name | Purpose | Source or default | Secret |
|---|---|---|---|
| `SharpMail__RecipientWhitelist__Mode` | `Off` delivers to the real recipients. `Redirect` delivers only to the listed addresses. | Required host setting, with no default. The AppHost sets `Off`. | No |
| `SharpMail__RecipientWhitelist__Addresses__0` | First redirect address. Use consecutive indexes for more. | Required when the mode is `Redirect` | No |
| `SharpMail__RecipientWhitelist__HeaderTemplateDirectory` | Directory containing optional HTML and text Liquid headers | Optional host setting. Missing files use embedded headers. | No |
| EmailAudit__Sink | Selects the audit store | Set per API by Aspire | No |
| Mailpit__SmtpEndpoint | Identifies the demo sender's SMTP endpoint | Supplied by Aspire | No |
| EmailAudit__BlobServiceEndpoint or EmailAudit__CosmosEmulatorEndpoint | Addresses the Blob or Cosmos emulator | Supplied for the selected provider | No |
| EmailAudit__BlobAccountKey | Authenticates to Azurite | Supplied for Blob | Yes |
| `ConnectionStrings__EmailStateBus` | Namespace connection for state publication and listening | Optional AppHost secret, omitted by default | Yes |
| ConnectionStrings__SharpMail | Connects to the SQL database | Supplied for SQL | Yes |

## Troubleshooting

| Symptom | Check | Action |
|---|---|---|
| SDK selection fails | Compare the installed patch with global.json | Select a compatible 11.0.1xx SDK. |
| Receipt lookup returns 404 | Compare the API port with the one used to submit | Use the original backend and attempt ID. |
| Startup pauses | Read the selected storage resource's dashboard logs | Wait for initialization before opening the OpenAPI document. |
