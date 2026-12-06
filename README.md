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

Reference `SharpMail.Core` and one store. Implement `IEmailSender` around your provider and register it.

```csharp
public sealed class MyProviderSender(MyProviderClient client) : IEmailSender
{
    // Scope the name to the provider account. Delivery lookups use it with the provider's message ID.
    public string Transport => "myprovider/prod";

    public async Task<EmailSendResult> SubmitAsync(Guid attemptId, EmailMessageInput message, CancellationToken token)
    {
        var response = await client.SendAsync(/* map message */, token);
        // Return Accepted: false only when the provider explicitly rejected the message.
        // Throw when the outcome is uncertain, such as a timeout. SharpMail then records Unknown.
        return new EmailSendResult(response.Ok, response.MessageId, response.Ok ? null : response.Code);
    }
}

services.AddSharpMail<MyProviderSender>();
services.AddSqlEmailAudit(connectionString);   // or AddBlobEmailAudit(container) / AddCosmosEmailAudit(container)
```

Then submit through `IEmailSubmissionService`.

```csharp
var attemptId = submission.NewAttemptId();      // quote this ID in a support ticket
var result = await submission.SubmitAsync(attemptId, correlationId: "order-1042", message, token);
```

Submitting the same ID with the same content returns the recorded result, so a retry never sends twice. Changed content under the same ID is a conflict. To deliberately send another copy, use a new ID. Look an attempt up with `IEmailAuditService.GetAsync(attemptId)`.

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

## Outcomes and resolving uncertain sends

| Status | Meaning |
|---|---|
| Pending | Recorded, send not finished. |
| Accepted | The provider accepted the message. |
| Failed | The provider explicitly rejected it. |
| Unknown | The send threw, timed out or was cancelled, so the provider may or may not have it. |

SharpMail never resends. Find attempts left Pending or Unknown with `SearchAsync`, check your provider, then settle one with `IEmailAuditService.ResolveAsync(attemptId, status, reason)`. A `Delivered` report from the provider also settles an attempt as Accepted.

Record provider callbacks with `RecordAsync`, identifying the attempt by its ID or by transport and provider message ID. Events are kept per recipient address (Delivered, Bounced, Complained, Suppressed, Opened and others) and repeated notifications are ignored.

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

## Searching and removing records

```csharp
var stale = await audit.SearchAsync(new AttemptQuery(Status: SubmissionStatus.Unknown, CreatedBefore: DateTimeOffset.UtcNow.AddHours(-1)), token);
await audit.DeleteAsync(attemptId, token);                      // one attempt, with its events and attachments
await audit.PurgeAsync(DateTimeOffset.UtcNow.AddDays(-90), token); // everything created before a date
```

Search filters by correlation ID, recipient address, status and creation date, newest first. SharpMail keeps records until you delete them. It never expires them on its own. Blob Storage has no query engine, so a search with only a status or dates reads its date index. Add a correlation ID or recipient to narrow it.

## Templates

Register one renderer and a source.

```csharp
services.AddFileEmailTemplateSource("EmailTemplates").AddLiquidEmailTemplates();
// or: services.AddRazorEmailTemplates(typeof(MyViews).Assembly);
```

Template keys are lowercase letters, digits, hyphens and underscores in slash-separated folders, such as `orders/receipt`, so a key means the same template in every source. Liquid files are `subject.liquid`, `body.html.liquid` and `body.txt.liquid`. Razor views are `/EmailTemplates/{key}/subject.cshtml`, `body.html.cshtml` and `body.txt.cshtml`. If both renderers are registered, inject the one you want, because `ITemplateRenderer` then reports that it is ambiguous. Razor works in web applications and worker hosts.

## Stores

| Registration | Provisioning |
|---|---|
| `AddSqlEmailAudit(connectionString, configure?)` | Apply the included EF Core migrations using `EmailAuditContext`. Transient connection failures are retried by default. |
| `AddBlobEmailAudit(containerClient)` | Supply an existing container. |
| `AddCosmosEmailAudit(container)` | Supply an existing container partitioned by `/attemptId`. Large attachments are split across items. |

The SQL template source needs its table. The script is `SqlEmailTemplateSource.SqlServerSchema`.

## Demo and development

The [demo guide](https://github.com/chandanbsd/sharp-mail-service/blob/main/demo/README.md) follows an order receipt and a password reset through a Web API, the workflow and all three stores. Run it from a clone with the .NET 11 SDK, the Aspire CLI and Podman: `ASPIRE_CONTAINER_RUNTIME=podman aspire run`, then `dotnet run demo/Walkthrough.cs --`.

Build with `dotnet build SharpMail.slnx`. The tests run against real SQL Server, Azure Blob Storage (Azurite) and Cosmos DB emulators when `SHARPMAIL_TEST_SQL`, `SHARPMAIL_TEST_BLOB` and `SHARPMAIL_TEST_COSMOS` are set, and skip those stores otherwise. CI sets all three. Run them with `dotnet test --project tests/SharpMail.Tests`. `dotnet pack -c Release` builds the twelve packages. Pushing a `v*` tag runs the release workflow, which publishes to nuget.org once a `NUGET_API_KEY` repository secret exists.
