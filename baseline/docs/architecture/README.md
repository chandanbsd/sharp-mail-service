# Architecture
covers: how a host renders content, records a message, submits it once and retrieves recipient history

## What the system is

SharpMail is a .NET library for auditing the exact message passed to a host's mail adapter. Its ASP.NET Core demo connects three instances to different audit stores. The repository contains an ADR template and no recorded architecture decisions.

## Big picture

```mermaid
flowchart LR
  Caller[Host application] --> Core[SharpMail]
  Core --> Store[Audit storage]
  Core --> Adapter[Host mail adapter]
  Adapter --> Mail[Mail service]
  Caller -->|Recipient notification| Core
```

```mermaid
flowchart TD
  UI[HTTP client or walkthrough] -->|HTTP| A[SQL API]
  UI -->|HTTP| B[Blob API]
  UI -->|HTTP| C[Cosmos API]
  A --> SQL[Azure SQL]
  B --> Blob[Azurite]
  C --> Cosmos[Cosmos emulator]
  A & B & C -->|SMTP| Inbox[Mailpit]
  A & B & C -->|Optional publication| Topic[email-state topic]
  Topic --> Subscription[demo-listener subscription]
  Subscription -->|One receiving instance| Logs[Demo API logs]
```

## Components

| Package | Responsibility and dependencies |
|---|---|
| Data | Owns message, attempt and event records, JSON representation, event identity and the storage interface. |
| Core | Depends on Data. Validates submissions, applies configured redirection using Fluid, invokes the sender and resolves delivery notifications. |
| Renderer.Liquid | Implements the Core renderer contract using Fluid with supplied content or a template source. |
| Templates | Depends on Data. Defines template content, source contract, key validation and rendered-content validation. |
| Templates.Files, Templates.Sql, Templates.AzureBlobStorage, Templates.AzureCosmosDb | Depend on Templates. Read Liquid content from files, SQL rows, Blob JSON or Cosmos items; do not write templates. |
| Renderer.Razor | Depends on Core and Templates. Uses ASP.NET Core MVC to render compiled views from application assemblies. |
| Store.AzureSqlServer | Implements Data's storage interface with EF Core: a JSON payload and a search summary per row, and separately keyed delivery rows. |
| Store.AzureBlobStorage | Keeps each attempt and its events in one blob, replaced only if its ETag still matches. Searchable values are blob metadata. |
| Store.AzureCosmosDb | Keeps items partitioned by attempt ID. A message over 512 KB is uploaded in parts and published when complete. Writes to an attempt are conditional on its item's ETag. |

## Key flows

```mermaid
sequenceDiagram
  participant H as Host
  participant R as Renderer
  participant T as Template source or compiled views
  H->>R: Render key and model
  R->>T: Read Liquid content or resolve compiled Razor views
  T-->>R: Subject and available bodies
  R->>R: Render and validate final content
  R-->>H: TemplateRenderResult
```

```mermaid
sequenceDiagram
  participant H as Host
  participant C as Submission service
  participant D as Store
  participant S as Sender
  H->>C: Submit ID and final message
  opt Whitelist mode is Redirect
    C->>C: Replace recipients and render headers for existing bodies
  end
  C->>D: Create Pending with outgoing message if absent
  alt Newly created
    C->>S: Submit once
    S-->>C: SDK outcome or exception
    C->>D: Write completion
    C-->>H: Observed outcome and persistence flag
  else Existing ID
    C->>D: Read attempt
    C-->>H: Recorded attempt or content conflict
  end
```

```mermaid
sequenceDiagram
  participant H as Host
  participant A as Audit service
  participant D as Store
  H->>A: Report recipient event
  opt Only provider reference supplied
    A->>D: Resolve transport and message ID
  end
  A->>D: Read attempt and validate recipient address
  A->>D: Append if address and event ID are new
  opt Stored event is Delivered and attempt is Pending or Unknown
    A->>D: Resolve as Accepted
  end
  H->>A: Look up attempt ID
  A->>D: Read attempt and delivery events
  A-->>H: Snapshot and history ordered by occurrence time
```

The demo business workflow publishes after a new submission outcome is persisted or a recipient event is appended. The API owns the optional Service Bus sender and hosted listener. All three API instances consume the same subscription.

```mermaid
sequenceDiagram
  participant W as Demo workflow
  participant S as SharpMail
  participant B as Service Bus
  participant L as Demo listener
  W->>S: Submit or record callback
  S-->>W: Persistence result
  opt New outcome or appended event
    W->>B: Publish state keyed by attempt ID
    B->>L: Deliver from shared subscription
    L->>L: Log attempt and recipient address if present
  end
```

## Data

```mermaid
erDiagram
  ATTEMPT ||--o{ DELIVERY_EVENT : records
  ATTEMPT ||--|| MESSAGE : contains
  MESSAGE ||--|{ RECIPIENT : addresses
```

Core stores a versioned fingerprint of the message the caller submitted, taken before redirection and redaction. Retries compare against it, so a later configuration change cannot cause a second send. A message with sensitive content is fingerprinted with a keyed HMAC.

Submission writes the versioned snapshot and SDK outcome. Audit writes each event with a recorded time and the recipient address it is about.

## Failure model

A failed initial write prevents sender invocation. A rejection is recorded as Failed. An exception, timeout or cancellation is recorded as Unknown, because the message may have been sent. If completion fails after invocation, the result carries the observed status and `OutcomePersisted=false`. A lookup can still show Pending. An exact repeat reads the stored state, even while the original call is running. SDK acceptance and delivery to a recipient are recorded independently. A delivery report that arrives first resolves the attempt, and the sender's later receipt is merged into it.

Publication is best effort. A process stop or broker failure after the audit write can leave a gap. A retry that reuses the stored result skips publication. The broker may redeliver a message.

## Interfaces and contracts

A host supplies an `IEmailSender` and calls `AddSharpMail<TSender>()` to register the scoped sender, submission and audit services. A sender the host registered earlier is kept. The sender receives the attempt ID and finalized message and returns an `EmailSendResult`. It supplies the transport name used for provider-ID lookup. `TimeProvider.System` supplies audit timestamps.

| Store registration | Host provides |
|---|---|
| `AddSqlEmailAudit` | SQL connection string and migrated schema. The registration disables ambient transaction enlistment. |
| `AddBlobEmailAudit` | An existing BlobContainerClient for the audit container. |
| `AddCosmosEmailAudit` | A Cosmos Container partitioned by /attemptId. |

A host can pass final content directly. Liquid registration accepts a root directory, an `IEmailTemplateSource`, or no source when callers supply `EmailTemplate` directly. Razor registration accepts assemblies containing compiled views with `AddRazorEmailTemplates(assemblies)`. Both register their concrete renderer and `ITemplateRenderer`. With both registered, resolving `ITemplateRenderer` fails as ambiguous. Liquid is transient and Razor is scoped.

Built-in sources validate slash-separated keys whose segments contain only ASCII letters, digits, hyphens and underscores. They return null for missing templates; renderers require a subject and at least one body. Final subject validation removes trailing CR/LF and rejects blank or remaining multiline subjects. Liquid uses strict variables and filters, a 100,000-step limit and HTML encoding only for the HTML body. Razor retains MVC encoding for every view and uses compiled application parts without view-start execution. Template storage is independent of audit storage.
