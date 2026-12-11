# Recipient history
covers: read the original snapshot and subsequent evidence for individual recipients

## What it is and why

Read the original snapshot and subsequent evidence for individual recipients.

## Who can use it

Anyone with access to the demo API can use this operation.

## What a person can do

```mermaid
flowchart LR
  SubmitCallback --> ReadAttempt --> InspectTimeline
```

POST /delivery-events reports whether a notification was appended. GET /attempts/{id} shows the stored sender, recipients, content, submission outcome and events ordered by occurrence time.

## When things go wrong

An unknown attempt returns 404 on lookup. A callback with an unresolved identifier returns 422. An address that is not a recipient of the attempt returns 400.

For redirected attempts, lookup shows the outgoing To list, cleared Cc and Bcc, and the bodies with their rendered headers. Delivery callbacks must name an address from the outgoing list.
