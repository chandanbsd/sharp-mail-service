# 00005 Package hardening
date: 2026-12-05

## End state

```mermaid
flowchart LR
    Host["Host application"] -->|model, sensitive values marked| Render["Liquid or Razor"]
    Render -->|content to send and content to store| Submit["Submission"]
    Host -->|already rendered content| Submit
    Submit -->|real values| Sender["Host sender"]
    Submit -->|redacted copy| Audit[("SQL, Blob or Cosmos")]
    Sender -->|accepted, rejected or unclear| Audit
    Host -->|delivery events, resolve, search, delete| Audit
```

*SharpMail records and protects the message. The host still owns sending.*

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Accepted: sender reports acceptance
    Pending --> Failed: sender reports rejection
    Pending --> Unknown: sender throws, times out or is cancelled
    Pending --> Accepted: Delivered event or host resolution
    Unknown --> Accepted: Delivered event or host resolution
    Pending --> Failed: host resolution
    Unknown --> Failed: host resolution
```

### Compatibility

- [ ] Public APIs and the stored audit format may change freely while the version is below 1.0. Audit records written before this work need not stay readable.
- [ ] The store packages are named `SharpMail.Store.*` and implement `IEmailAuditStore`, because "context" is an EF Core term that does not fit the Blob and Cosmos stores.

### Recipient whitelist

- [ ] Every host states a mode, `Off` or `Redirect`. A missing or invalid mode, an unknown setting under the whitelist section, or `Redirect` without a valid address stops the application at startup, before any mail is sent.
- [ ] The addresses are a plain array, bound by the standard configuration binder. In environment variables each address is its own indexed key. There is no custom parser.
- [ ] `Off` delivers to the intended recipients and ignores any leftover addresses. `Redirect` delivers to the listed addresses only.
- [ ] The HTML whitelist header is visible inside the message body, including for HTML with no body tag or with a body tag inside a comment.

### Outcomes and operations

- [ ] `Failed` is recorded only when the sender explicitly reports a rejection. An exception, timeout or cancellation records `Unknown`.
- [ ] A host can list stale `Pending` and `Unknown` attempts and resolve them with a reason. SharpMail never resends.
- [ ] A host can search attempts by correlation ID, recipient, date and status.
- [ ] Send failures and failures to persist an outcome are logged, without message content or sensitive values.
- [ ] A later release can add message fields without turning an unchanged retry into a conflict. The stored schema version is honoured.

### Message, templates and delivery events

- [ ] A message can carry attachments, inline images and custom headers. Headers that SharpMail or the message already owns are rejected.
- [ ] Attachment content is stored with the attempt. A message size limit is configurable, defaults to 10 MB, and every audit store holds a message up to the limit.
- [ ] Omitted Cc, Bcc and other optional lists are valid. Recipient count and size limits are enforced before sending.
- [ ] Liquid accepts nested objects and lists.
- [ ] Delivery events are matched by email address. Kinds include `Delivered`, `Deferred`, `Bounced`, `Complained`, `Suppressed` and `Opened`.
- [ ] The result of recording an event states plainly whether it was recorded, was a duplicate or matched no attempt.

### Redaction

- [ ] A host marks an individual value as sensitive. This is meant only for secrets such as reset links, one-time codes and access tokens.
- [ ] The recipient gets the real value. The stored copy shows `[REDACTED]` wherever a template output it, in subject and bodies, whatever formatting or encoding the template applied.
- [ ] Liquid and Razor follow the same rules.
- [ ] A host that renders content itself supplies both the content to send and the content to store.
- [ ] A sensitive attachment keeps its name, size and type in the audit, without its content.
- [ ] Printing or serializing a sensitive value gives `[REDACTED]`.
- [ ] A template can only output a sensitive value. It cannot branch on it or compare it.
- [ ] Retry detection for sensitive content uses a keyed hash with a host-configured secret. Without the key, the send fails before anything is sent.
- [ ] The documentation states the limit: an unmarked secret is stored as is.

### Retention

- [ ] Content is kept until the host asks otherwise.
- [ ] A host can delete one attempt, or purge attempts older than a date, including their events and attachments. Deleting an attempt also removes its protection against a repeat send.

### Integration and stores

- [ ] Razor rendering works in a worker host with no web application.
- [ ] Using both renderers never selects one silently by registration order.
- [ ] A renderer brings no template source or storage dependency that the host did not choose.
- [ ] Registration respects services the host registered first.
- [ ] SQL hosts can configure resiliency, schema and provider options. Looking up a provider message ID uses an index.
- [ ] The three audit stores behave the same for completion, duplicates, provider ID limits and lookups.
- [ ] Template keys behave the same, including letter case, across every template source and operating system.
- [ ] Unchanged templates are not parsed again on every render.

### Packaging and project health

- [ ] Packages target `net10.0` and `net11.0`.
- [ ] Packages are MIT licensed, versioned `0.1.0`, and carry a description, author, repository link, symbols, source link and API documentation. The SQL template schema reaches consumers.
- [ ] Pushing a version tag builds, tests, packs and publishes to nuget.org. Nothing publishes until the owner adds the key and pushes a tag.
- [ ] Automated tests cover retries, conflicts, failure paths, the whitelist, redaction, delivery events and retention. One shared suite runs against all three audit stores.
- [ ] CI runs the tests and the format check, and both pass.
- [ ] The package README is correct and its links work from nuget.org. A changelog exists.
- [ ] The demo and walkthrough work with the new behaviour.
- [ ] The work arrives as stacked pull requests.

### Out of scope

Built-in senders and provider adapters, queues, scheduling and an outbox, template localisation and versioning, demo API authentication and durable demo event publishing.

### Earlier contracts this changes

- `00001`: the explicit mode replaces "a missing or null whitelist means normal delivery" and "an empty list rejects the send".
- `00003`: submission outcomes now include `Unknown`.

## Arrival decisions

### D1. Harden and make adoptable, with sending left to the host
Why: It fixes the defects and the main adoption blockers while the message model settles.
Not taken: Adding adapters and an outbox, a much longer effort that depends on a stable message model. Fixing defects only, which leaves attachments, headers and richer data missing.

### D2. Break APIs and the stored format cleanly
Why: The package has not reached a major version.
Not taken: Keeping old records readable, or keeping old APIs alongside new ones, both of which add legacy handling nobody needs.

### D3. Require an explicit whitelist mode
Why: Only this catches a missing or misspelled setting before real mail is sent.
Not taken: Defaulting to `Off`, which still sends real mail on a typo. A delimited string, which needs a hand-written parser; the standard array binding is used instead.

### D4. The host resolves unclear outcomes
Why: SharpMail cannot know whether an unclear send arrived.
Not taken: Resolving by callbacks only, which can leave attempts unresolved for good. Automatic expiry, which can label a delivered email as failed and invite a duplicate.

### D5. Store attachment content in full
Why: Support must be able to see exactly what was sent.
Not taken: Fingerprints only, which cannot retrieve the file. Leaving attachments out, which blocks invoices and similar mail.

### D6. Target .NET 10 and .NET 11
Why: .NET 10 is the long-term support release.
Not taken: .NET 10 only, which gives .NET 11 users older dependencies. .NET 11 only, which keeps adoption narrow.

### D7. MIT, `0.1.0`, publish to nuget.org on a tag
Why: Other projects need a clear right to use it and a place to get it.
Not taken: A private feed, which needs consumer credentials. Build only, which postpones adoption.

### D8. Keep content by default, with host-controlled deletion
Why: Retrieving the exact email is the purpose of the audit.
Not taken: Expiry by default, which loses history and needs a background job. Metadata only by default, which hides what was sent.

### D9. Redact individually marked values before rendering
Why: It removes only the secret, and formatting in a template cannot carry it into the stored copy.
Not taken: One redact flag per render, which loses the whole email. Replacing secret strings after rendering, which misses encoded or reformatted copies.

## Settles
none
