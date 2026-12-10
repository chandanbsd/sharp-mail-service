# SharpMail

SharpMail records the finalized message before your application's mailer sends it, so support can retrieve the exact attempt later. An attempt holds the sender, recipients, subject, both bodies, attachments, headers, a correlation ID, UTC timestamps, the send outcome and each recipient's delivery history. SharpMail does not send mail itself. You supply a small adapter around your provider's SDK.

It targets .NET 10 and .NET 11 and is MIT licensed. The [architecture guide](https://github.com/chandanbsd/sharp-mail-service/blob/main/baseline/docs/architecture/README.md) explains the lifecycle, and the [changelog](https://github.com/chandanbsd/sharp-mail-service/blob/main/CHANGELOG.md) lists what changed.

## Packages

| Package | Use it for |
|---|---|
| SharpMail.Core | Submission, lookup, delivery recording, the recipient whitelist and redaction. Every host needs it. |
| SharpMail.Data | Message and audit records and the storage contract. Pulled in by the others. |
| SharpMail.Store.AzureSqlServer | Store attempts in SQL Server or Azure SQL, with EF Core migrations. |
| SharpMail.Store.AzureBlobStorage | Store attempts in Azure Blob Storage. |
| SharpMail.Store.AzureCosmosDb | Store attempts in Azure Cosmos DB. |
| SharpMail.Templates | The template renderer interface, template keys and the source contract. |
| SharpMail.Renderer.Liquid | Render Liquid templates. |
| SharpMail.Renderer.Razor | Render compiled Razor views. |
| SharpMail.Templates.Files | Read Liquid templates from files. |
| SharpMail.Templates.Sql | Read Liquid templates from SQL Server. |
| SharpMail.Templates.AzureBlobStorage | Read Liquid templates from Azure Blob Storage. |
| SharpMail.Templates.AzureCosmosDb | Read Liquid templates from Azure Cosmos DB. |

Pick exactly one store. Registering a second one throws. Templates are optional: you can submit content you rendered yourself.

## Quick start

Reference `SharpMail.Core` and one store, here `SharpMail.Store.AzureSqlServer`.

**1. Choose where mail goes.** Every host must state this, or it does not start. Outside production, redirect everything to an inbox you control.

```json
{
  "SharpMail": {
    "RecipientWhitelist": { "Mode": "Redirect", "Addresses": ["qa@example.com"] }
  }
}
```

**2. Wrap your provider's SDK** in an `IEmailSender`.

```csharp
public sealed class MyProviderSender(MyProviderClient client) : IEmailSender
{
    // Scope the name to the provider account. Delivery lookups use it with the provider's message ID.
    public string Transport => "myprovider/prod";

    public async Task<EmailSendResult> SubmitAsync(Guid attemptId, EmailMessageInput message, CancellationToken token)
    {
        // Map the message, and attach attemptId as provider metadata so callbacks can echo it back.
        var response = await client.SendAsync(attemptId, message, token);

        // Return Accepted: false only when the provider explicitly rejected the message.
        // Throw when the outcome is uncertain, such as a timeout. SharpMail then records Unknown.
        return new EmailSendResult(response.Ok, response.MessageId, response.Ok ? null : response.Code);
    }
}
```

SharpMail logs only the type of an exception your sender throws, because SDK exceptions can carry addresses or reset links. Log what you need inside the sender.

**3. Register** the sender and one store.

```csharp
builder.Services.AddSharpMail<MyProviderSender>();
builder.Services.AddSqlEmailAudit(builder.Configuration.GetConnectionString("SharpMail")!);
```

**4. Send.** Save the attempt ID with your own record before you submit, and reuse it for every retry of that email.

```csharp
public sealed class ReceiptMailer(IEmailSubmissionService submission, IOrderStore orders, ILogger<ReceiptMailer> logger)
{
    public async Task SendAsync(Order order, CancellationToken token)
    {
        if (order.ReceiptAttemptId is not { } attemptId)
        {
            attemptId = submission.NewAttemptId();
            order.ReceiptAttemptId = attemptId;
            await orders.SaveAsync(order, token);   // must be durable before the send
        }

        var message = new EmailMessageInput(
            Sender: new("store@example.com", "Example Store"),
            To: [new(order.CustomerEmail)],
            Cc: [],
            Bcc: [],
            ReplyTo: null,
            Content: new($"Receipt for order {order.Number}", HtmlBody: null, TextBody: "Thank you for your order."));

        var result = await submission.SubmitAsync(attemptId, $"order-{order.Number}", message, token);

        if (!result.OutcomePersisted)
            logger.LogError("Attempt {AttemptId} finished as {Status}, but the audit record was not updated",
                attemptId, result.Attempt.Status);

        if (result.Attempt.Status is SubmissionStatus.Pending or SubmissionStatus.Unknown)
            logger.LogWarning("Attempt {AttemptId} may or may not have been sent. Check the provider before sending again",
                attemptId);
        else if (result.Attempt.Status is SubmissionStatus.Failed)
            logger.LogWarning("The provider rejected attempt {AttemptId}: {Code}", attemptId, result.Attempt.FailureCode);
    }
}
```

Submitting the same ID with the same content returns the recorded result without calling your sender again. Changed content under the same ID throws `AttemptConflictException`. Use a new ID only when you intend to send another copy. Deleting or purging a record frees its ID, so keep records for longer than your application might retry.

Look an attempt up with `IEmailAuditService.GetAsync(attemptId, token)`.

## Configuration

SharpMail reads the `SharpMail` configuration section, or you can set options in code with `AddSharpMail<TSender>(o => ...)`. Unknown keys fail startup, so a typo cannot silently turn a safety setting off.

```json
{
  "SharpMail": {
    "RecipientWhitelist": { "Mode": "Redirect", "Addresses": ["qa@example.com", "team@example.com"] },
    "MaxRecipients": 100,
    "MaxMessageBytes": 10485760,
    "FingerprintKey": "a secret of at least 16 characters, from your secret store"
  }
}
```

- **`RecipientWhitelist:Mode` is required.** `Off` sends to the real recipients. `Redirect` sends every message only to `Addresses` and adds a header showing who it was meant for. Use `Redirect` in every non-production environment. There is no default, so a missing setting stops the host at startup instead of mailing real customers.
- **`Addresses` is an array.** In environment variables write one key per address, such as `SharpMail__RecipientWhitelist__Addresses__0` and `SharpMail__RecipientWhitelist__Addresses__1`. Configuration sources merge arrays by position, so an override should set every index it means to replace, and a shorter override leaves the later entries of the base list in place.
- **`MaxMessageBytes`** limits bodies, headers and attachments together. The default is 10 MB, and every store holds a message of that size.
- **`FingerprintKey`** is required to send messages that contain redacted secrets (see below).
- **`PreviousFingerprintKeys`** lets you rotate that key. Move the old value here (`SharpMail__PreviousFingerprintKeys__0`) and keep it for as long as an attempt made with it might be retried.

## Outcomes and resolving uncertain sends

| Status | Meaning |
|---|---|
| Pending | Recorded, send not finished. |
| Accepted | The provider accepted the message. |
| Failed | The provider explicitly rejected it. |
| Unknown | The send threw, timed out or was cancelled, so the provider may or may not have it. |

SharpMail never resends. Find attempts left Pending or Unknown with `SearchAsync`, check your provider, then settle one, naming who decided:

```csharp
await audit.ResolveAsync(attemptId, SubmissionStatus.Accepted, "Confirmed in the provider console", actor: "pat@example.com", token);
```

The record keeps the previous status, the actor, the reason and the time, alongside whatever your sender reported. A `Delivered` report from the provider also settles an attempt as Accepted.

Record provider callbacks with `RecordAsync`, identifying the attempt by its ID or by transport and provider message ID:

```csharp
var outcome = await audit.RecordAsync(attemptId: null, "myprovider/prod", providerMessageId,
    new DeliveryNotificationInput(providerEventId, recipientAddress, DeliveryKind.Bounced, occurredAtUtc), token);
```

Events are kept per recipient address (Delivered, Bounced, Complained, Suppressed, Opened and others) and a repeated event ID for the same address is ignored. SharpMail does not authenticate callbacks, so verify them before you record them. When the result is `Unmatched`, nothing is stored: keep the callback and replay it if you need it.

## Redacting secrets

Password reset links and one-time codes should reach the recipient but not sit in your audit store. Mark them when you build the template model:

```csharp
var model = new Dictionary<string, object?>
{
    ["customer_name"] = "Pat",
    ["reset_link"] = Sensitive.Value(link),
    ["one_time_code"] = Sensitive.Value(code)
};
var content = await renderer.RenderAsync("account/password-reset", model, token);
```

The renderer produces two versions: the real content to send and a copy with `[REDACTED]` in place of each marked value, which is what gets stored. Liquid and Razor behave the same. A template can only output a marked value, not compare it or branch on it. Printing or serializing a marked value in your own code gives the placeholder. If you render content yourself, supply both versions in `EmailMessageInput.Content` and `Content.Redacted`. Attachments marked sensitive keep only their name, size and type.

**SharpMail can only redact what you mark.** A secret you do not mark is stored as it is, wherever it appears.

**Razor views run your C# with the real values.** A view renders once to send and once to store, and during the first pass a marked value reads as itself. Use only templates you trust, and keep them deterministic: no logging, no side effects, no output that depends on the clock or random values.

## Searching and removing records

```csharp
var query = new AttemptQuery(Status: SubmissionStatus.Unknown, CreatedBefore: DateTimeOffset.UtcNow.AddHours(-1));
while (await audit.SearchAsync(query, token) is { Count: > 0 } page)
{
    // ...review the page
    query = query with { After = AttemptCursor.From(page[^1]) };
}

await audit.DeleteAsync(attemptId, actor: "pat@example.com", token);                      // one attempt, with its events and attachments
await audit.PurgeAsync(DateTimeOffset.UtcNow.AddDays(-90), actor: "retention-job", token); // everything created before a date
```

Search filters by correlation ID, recipient address, status and creation date, newest first, up to 500 per page. SharpMail keeps records until you delete them. It never expires them on its own.

A deleted record is gone, so the evidence of who deleted it is in your logs: delete, purge and manual resolution each log the actor at Information level. Send those logs somewhere the people who can delete records cannot edit.

## Templates

Register one renderer and a source.

```csharp
services.AddFileEmailTemplateSource("EmailTemplates").AddLiquidEmailTemplates();
// or: services.AddRazorEmailTemplates(typeof(MyViews).Assembly);
```

Template keys are lowercase letters, digits, hyphens and underscores in slash-separated folders, such as `orders/receipt`, so a key means the same template in every source. Liquid files are `subject.liquid`, `body.html.liquid` and `body.txt.liquid`. Razor views are `/EmailTemplates/{key}/subject.cshtml`, `body.html.cshtml` and `body.txt.cshtml`. If both renderers are registered, inject the one you want, because `ITemplateRenderer` then reports that it is ambiguous. Razor works in web applications and worker hosts.

## Stores

| Registration | Provisioning | Good to know |
|---|---|---|
| `AddSqlEmailAudit(connectionString, configure?)` | Apply the included EF Core migrations using `EmailAuditContext`. | Indexed lookup and search. Transient connection failures are retried by default. The recommended choice if you have no other constraint. |
| `AddBlobEmailAudit(containerClient)` | Supply an existing container. | One blob per attempt, rewritten on each change. There is no query engine, so search and lookup by provider message ID list the whole container. Suited to low volume with a retention limit. |
| `AddCosmosEmailAudit(container)` | Supply an existing container partitioned by `/attemptId`. | Messages over 512 KB are split across items. Search and provider lookup query across partitions. |

Upgrading from 0.1.0: apply the new SQL migration before you start the new version. All three stores read records written by 0.1.0, but 0.1.0 cannot read every record the new version writes to Blob or Cosmos, so do not run both against one store.

The SQL template source needs its table. The script is `SqlEmailTemplateSource.SqlServerSchema`.

## Before you go to production

SharpMail records what your application asked to send and what it was told afterwards. These remain yours:

- **Callbacks.** Authenticate them, map your provider's statuses (including a send accepted for only some recipients), and keep the ones that come back `Unmatched`.
- **Access.** Records hold message bodies, Bcc recipients and attachments. Restrict who can read them, and grant delete and purge to fewer people.
- **Alerts.** Watch for attempts that stay Pending or Unknown, the error logged when an outcome is not saved, and unmatched callbacks.
- **Retention and recovery.** Schedule `PurgeAsync`, and rehearse a restore. A restore that loses recent records also loses the protection against sending them again.
- **What is not recorded.** The final MIME your provider builds, who read a record, requests rejected by validation, the original recipients of a redirected message (except in the body header), and which template version produced the content.

## Demo and development

The [demo guide](https://github.com/chandanbsd/sharp-mail-service/blob/main/demo/README.md) follows an order receipt and a password reset through a Web API, the workflow and all three stores. Run it from a clone with the .NET 11 SDK, the Aspire CLI and Podman: `ASPIRE_CONTAINER_RUNTIME=podman aspire run`, then `dotnet run demo/Walkthrough.cs --`.

Build with `dotnet build SharpMail.slnx`. The tests run against real SQL Server, Azure Blob Storage (Azurite) and Cosmos DB emulators when `SHARPMAIL_TEST_SQL`, `SHARPMAIL_TEST_BLOB` and `SHARPMAIL_TEST_COSMOS` are set, and skip those stores otherwise. CI sets all three. Run them with `dotnet test --project tests/SharpMail.Tests`. `dotnet pack -c Release` builds the twelve packages. Pushing a `v*` tag runs the release workflow, which publishes to nuget.org once a `NUGET_API_KEY` repository secret exists.
