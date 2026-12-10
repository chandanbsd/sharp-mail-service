# Submit and identify an attempt
covers: allocating a reference and submitting a finalized message

## The flow

```mermaid
flowchart LR
  Caller --> Submission --> Store --> Sender
```

[System architecture and key flows](../architecture/README.md#key-flows)

## Walkthrough

The service allocates a version 7 GUID on request. Submission validates addresses and content before trying to create the snapshot. Only the successful creator calls the adapter. A competing caller matches its input against the fingerprint of the originally submitted message.

`src/SharpMail.Core/Services/EmailSubmissionService.cs`

```csharp
return new(existing.ToResult(), Reused: true, OutcomePersisted: true);
```

## Alternatives and why this one

A fresh attempt ID permits another intentional send. Reusing the ID preserves one submission per reference, which the concurrent case in demo/Walkthrough.cs checks.

## Pitfalls and failure modes

Changed content conflicts. The adapter returning a rejection produces Failed. An adapter exception, timeout or cancellation produces Unknown: the message may have been sent, so check the provider before sending it under a new ID. An unsuccessful completion write leaves the caller with the observed outcome and a false persistence flag.

Deleting or purging an attempt frees its ID. A later submission with that ID sends again.

## Practice

1. Change only the correlation ID on a repeat. Expect the original correlation ID.
2. Trace a retry while the adapter is still running. Expect the existing Pending snapshot.
3. Make the adapter throw a timeout. Expect Unknown, and no second call when the same ID is submitted again.
