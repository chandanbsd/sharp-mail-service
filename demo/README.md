# SharpMail order receipt demo

Render a receipt, submit the exact rendered email to local SMTP, and retrieve its audit trail by attempt ID. Aspire runs the same controller-based API against all three SharpMail audit sinks so you can repeat the workflow without changing the request payloads.

| Layer | Entry point | Responsibility |
| --- | --- | --- |
| API | [EmailAttemptsController](SharpMail.Demo.Api/Controllers/EmailAttemptsController.cs) | Binds and validates HTTP requests and maps workflow results to HTTP responses. The [composition root](SharpMail.Demo.Api/Program.cs) registers the business and data layers. |
| Business | [AuditedEmailWorkflow](SharpMail.Demo.Business/Services/AuditedEmailWorkflow.cs) | Connects the application's receipt flow to SharpMail's renderer, submission service, and audit service. The Liquid receipt templates live in this project. |
| Data | [Audit sink registration](SharpMail.Demo.Data/Extensions/AuditSinkServiceCollectionExtensions.cs) and [MailpitEmailSender](SharpMail.Demo.Data/EmailTransport/MailpitEmailSender.cs) | Registers and initializes the selected SharpMail audit sink and adapts the finalized message to SMTP. |

## Start the local services

Install the .NET SDK selected by [global.json](../global.json) and Aspire CLI 17, then start your Podman machine. Run this from the repository root.

```sh
ASPIRE_CONTAINER_RUNTIME=podman aspire run
```

The first run builds the API image and pulls Mailpit, the Azure SQL development image, Azurite, and the Cosmos DB emulator. The API waits for its audit sink to initialize before accepting requests. Use the dashboard URL printed by Aspire to check readiness and startup logs.

| Audit sink | API base URL | OpenAPI document |
| --- | --- | --- |
| Azure SQL | `http://localhost:18081` | [SQL OpenAPI](http://localhost:18081/openapi/v1.json) |
| Azure Blob Storage | `http://localhost:18082` | [Blob OpenAPI](http://localhost:18082/openapi/v1.json) |
| Cosmos DB | `http://localhost:18083` | [Cosmos OpenAPI](http://localhost:18083/openapi/v1.json) |

Mailpit accepts recipients in `@demo.invalid` and captures the messages at `http://localhost:18025`. Its API is used by the walkthrough to verify exactly one SMTP message per attempt. The demo endpoints and emulator credentials are for local development. Named audit volumes retain the records across normal Aspire stops.

## Send and audit a receipt

Run the following requests with `curl` and `jq` in the same shell. Pick any API base URL from the table.

### 1. Render the receipt

```sh
api_url=http://localhost:18081
receipt_content=$(curl -fsS "$api_url/preview" \
  -H 'Content-Type: application/json' \
  -d '{"templateKey":"orders/receipt","model":{"orderNumber":"42","customerName":"Pat & Jo"}}')
printf '%s\n' "$receipt_content" | jq .
```

`ITemplateRenderer` returns a subject, an HTML body, and a plain-text body. Liquid escapes `&` in the HTML body. Previewing leaves audit storage and SMTP untouched.

### 2. Submit the finalized message

```sh
attempt_id=$(curl -fsS -X POST "$api_url/attempt-ids" | jq -er '.attemptId')
submission=$(jq -n --argjson content "$receipt_content" '{
  correlationId: "order-42",
  message: {
    sender: {address: "store@demo.invalid", displayName: "Example Store"},
    to: [{address: "customer@demo.invalid", displayName: "Pat & Jo"}],
    cc: [],
    bcc: [{address: "archive@demo.invalid"}],
    replyTo: {address: "support@demo.invalid"},
    content: $content
  }
}')
curl -fsS -X PUT "$api_url/attempts/$attempt_id" \
  -H 'Content-Type: application/json' -d "$submission" | jq .
```

Keep the attempt ID with the business record so support can look up this specific send. SharpMail saves the finalized sender, recipients, and both bodies before it calls `IEmailSender`. A successful SMTP handoff records `Accepted` and the acceptance time.

Repeat the same PUT to see `reused: true`. Changing the message under the same attempt ID returns HTTP 409. Use a fresh attempt ID to intentionally send another copy. Both attempts can use the same `correlationId`.

### 3. Record delivery and inspect the audit

```sh
delivery_callback=$(jq -n --arg attemptId "$attempt_id" --arg occurredAtUtc "$(date -u +%FT%TZ)" '{
  attemptId: $attemptId,
  notification: {
    eventId: "receipt-delivered-1",
    recipientAddress: "customer@demo.invalid",
    kind: "Delivered",
    occurredAtUtc: $occurredAtUtc
  }
}')
curl -fsS "$api_url/delivery-events" \
  -H 'Content-Type: application/json' -d "$delivery_callback" | jq .
curl -fsS "$api_url/attempts/$attempt_id" | jq .
```

The event is simulated because Mailpit captures SMTP locally. In an application, authenticate the provider callback and map its payload to `DeliveryNotificationInput`. Use the echoed attempt ID when available. Later callbacks can also identify the attempt by `transport` and `providerMessageId`. The recipient address identifies who the report is about and must be one of the attempt's stored `To`, `Cc` or `Bcc` addresses. A `Delivered` report also resolves a `Pending` or `Unknown` attempt as `Accepted`. Replaying the same callback returns `appended: false`. An unresolved attempt returns HTTP 422 so the caller can retain the callback for reconciliation.

The GET response returns the original finalized message, the SMTP outcome, and the recipient event history. If SMTP rejected the message, the persisted outcome is `Failed`. If the sender threw or timed out, the outcome is `Unknown` until a delivery event or a host resolves it. If the completion write failed after contacting SMTP, the PUT returns HTTP 503 with `outcomePersisted: false`. Use the attempt ID to reconcile the observed outcome with the stored record before resending.

## Verify all three sinks

```sh
dotnet run demo/Walkthrough.cs --
```

Pass `sql`, `blobs`, or `cosmos` after `--` to verify individual sinks. The [walkthrough](Walkthrough.cs) checks template escaping, unchanged retries, conflicts, both callback lookup methods, duplicate callback handling, audit lookup, and persisted SMTP rejection. It also sends six competing requests for the same attempt ID and verifies that Mailpit captured only the winning message.

## Adopt the integration

1. Implement `IEmailSender` for the application's email provider and register it with `AddSharpMail<TSender>()`. Use a stable transport name scoped to the provider account and return the provider message ID when available. The [Mailpit adapter](SharpMail.Demo.Data/EmailTransport/MailpitEmailSender.cs) shows how to carry the SharpMail attempt ID into the provider request.
2. Choose one audit sink. The [data registration](SharpMail.Demo.Data/Extensions/AuditSinkServiceCollectionExtensions.cs) shows all three package registration calls and the local provisioning each one needs.
3. Inject `IEmailSubmissionService` and `IEmailAuditService` into the application's workflow. Register `AddLiquidEmailTemplates` if the application uses Liquid. Submit the finalized message, including the actual recipient lists and both supplied bodies.

| Package registration | Provision for your host |
| --- | --- |
| `AddSqlEmailAudit(connectionString)` | Apply the included EF Core migrations with `EmailAuditContext`. |
| `AddBlobEmailAudit(containerClient)` | Create a blob container and pass an authenticated `BlobContainerClient`. |
| `AddCosmosEmailAudit(container)` | Create a Cosmos DB for NoSQL container with partition key `/attemptId` and pass the SDK container. |

The demo uses gateway mode and HTTPS for the Cosmos DB emulator. The development certificate exception is scoped to the configured emulator endpoint. Use normal TLS validation and authenticated clients for Azure resources. [Microsoft's Cosmos DB emulator documentation](https://learn.microsoft.com/en-us/azure/cosmos-db/emulator-linux)

The API container publishes a Debug build with portable symbols. To trace a request, attach a debugger to the selected API container's `dotnet` process and set a breakpoint in `EmailSubmissionService.SubmitAsync`. [Microsoft's container attachment guide](https://learn.microsoft.com/en-us/visualstudio/debugger/attach-to-process-running-in-docker-container)

## Observe email state on Azure Service Bus

Use a Service Bus namespace with a topic named `email-state` and a subscription named `demo-listener`. Before starting Aspire, set its `ConnectionStrings__EmailStateBus` environment variable to a namespace connection string with Send and Listen permissions. Aspire passes the setting to the demo APIs. Leaving it unset runs the SMTP and webhook walkthrough on their own.

Run `dotnet run demo/Walkthrough.cs -- blobs` with the services running. In the Aspire dashboard, search the API logs for the receipt attempt ID printed by the walkthrough. The APIs share a subscription, so different API instances can log events for the same attempt. Expect `Accepted` from SMTP, then webhook events `Delivered` for the To address and `Bounced` for the Cc address. The rejected send has a separate attempt ID and produces `Failed`. A REST sender that reports SDK acceptance follows the same submission path.

The HTTP callback simulates an incoming provider webhook. The Service Bus subscription receives outgoing notifications of committed changes. Publication is best effort. If the process stops or the broker is unavailable after an audit write, the notification can be missed. Replaying a recorded change does not republish it. Service Bus can also redeliver a message to the listener.
