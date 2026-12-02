# 00001 Recipient whitelist

Date: 2026-12-01

## End state

```mermaid
flowchart LR
    Config["Effective recipient whitelist"] -->|Missing or null| Normal["Deliver to the intended recipients"]
    Config -->|Nonempty array| QA["Deliver every message exclusively to the listed recipients"]
    Config -->|Empty array| Error["Reject the send with a configuration error"]
```

- [ ] A missing or null whitelist preserves normal delivery and the normal message presentation.
- [ ] A non-null JSON array enables whitelist mode for every outgoing message, including when supplied by environment-specific application settings.
- [ ] With a nonempty list, every listed address receives the message even when it was absent from the original To, Cc and Bcc. No address outside the list receives it.
- [ ] For redirected messages, the bottom of the standardized top section shows the original intended To, Cc and Bcc addresses under their respective labels.
- [ ] An empty list rejects the send, reports a clear configuration error to the caller and results in zero deliveries.

## Arrival decisions

### D1. Redirect every message to the entire list

Dev and QA need to receive customer-bound messages even when the intended recipients have no overlap with the list. Filtering the intended recipients would lose those messages.

### D2. Show original Bcc alongside To and Cc in whitelist mode

The redirected audience needs to inspect all intended recipients. Omitting Bcc would leave part of the delivery intent invisible to dev and QA.

### D3. Reject sends when the list is empty

An empty array enables whitelist mode with zero permitted recipients. Silently skipping delivery would hide the configuration error from the caller. Falling back to normal delivery would send outside the list.

## Settles

None.
