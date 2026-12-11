# Reconstruct recipient history
covers: resolving callback references and reading an attempt with ordered events

## The flow

```mermaid
flowchart LR
  Callback --> Audit --> Storage --> History
```

[System architecture and key flows](../architecture/README.md#key-flows)

## Walkthrough

A callback supplies the attempt ID, or the service queries by transport and provider message ID. It also supplies the recipient address and the provider's stable event ID. The recorder checks that the address is one the attempt was stored with, which after redirection means a whitelist address, and treats the address and event ID together as the event's identity. A Delivered event also resolves a Pending or Unknown attempt as Accepted. Lookup reads both the attempt and events.

`src/SharpMail.Core/Services/EmailAuditService.cs`

```csharp
if (matches.Count != 1) return null;
```

## Alternatives and why this one

The direct attempt reference can resolve before a provider ID has been recorded. The provider reference also works when a host has only the transport identifiers.

## Pitfalls and failure modes

Unknown or ambiguous references return `Unmatched`, which is logged but not stored. An address that is not a recipient of the attempt fails validation. A repeat returns `Duplicate`, and the stored event decides the outcome even if the repeat reports a different kind.

## Practice

1. Report the same event ID for the To address and the Cc address. Expect two distinct events.
2. Read two events received in reverse occurrence order. Expect the earlier occurrence first.
3. Report Delivered before the adapter returns. Expect Accepted, with the provider message ID kept once the adapter finishes.
