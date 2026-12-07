# Changelog

All notable changes are listed here. The project follows [semantic versioning](https://semver.org/). Until 1.0, a minor version may include breaking changes.

## 0.1.0

First public release.

### Submission and audit
- A recipient whitelist with an explicit `Mode` of `Off` or `Redirect`, and `Addresses` as an array. The host fails at startup when it is missing or misconfigured.
- Outcomes are honest: `Failed` only when the provider rejected the message. An exception, timeout or cancellation records `Unknown`. The host settles Pending and Unknown attempts with `ResolveAsync` and a reason. SharpMail never resends.
- Attachments, custom headers and nested Liquid data are supported. Attachments are stored in full, up to a 10 MB message limit that every store holds.
- Delivery events are recorded by recipient address, including Complained, Suppressed and Opened.
- A versioned message fingerprint recognises an unchanged retry.

### Redaction
- Mark secrets such as reset links and one-time codes with `Sensitive.Value(...)`. The recipient gets the real value and the stored copy holds `[REDACTED]`. Liquid and Razor follow the same rules.
- Sensitive attachments store only their name, size and type.
- Sensitive content requires a `FingerprintKey` and uses a keyed HMAC fingerprint.
- Secrets that are not marked are stored as they are.

### Storage
- SQL Server, Azure Blob Storage and Azure Cosmos DB stores share one contract test suite.
- Search by correlation ID, recipient, status and date. Delete one attempt, or purge everything created before a date.

### Templates
- Liquid and compiled Razor renderers, with file, SQL, Blob and Cosmos template sources.
- Razor works in worker hosts. Registering both renderers makes `ITemplateRenderer` ambiguous and fails with a clear message.
- Template keys are lowercase letters, digits, hyphens and underscores.

### Naming
- Store packages are `SharpMail.Store.AzureSqlServer`, `SharpMail.Store.AzureBlobStorage` and `SharpMail.Store.AzureCosmosDb`, and the storage contract is `IEmailAuditStore`. "Context" was an EF Core term that did not fit Blob or Cosmos.

### Packaging
- Targets .NET 10 and .NET 11. MIT licensed.
