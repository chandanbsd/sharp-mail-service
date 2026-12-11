# Email state notifications
covers: finding a receipt’s recorded submission and delivery changes in the demo API logs

## What it is and why

The optional Service Bus listener shows when the demo records a submission outcome or a recipient delivery update. The receipt attempt ID connects those entries across API logs.

## Who can use it

A demo operator needs access to the Aspire dashboard and a configured namespace with Send and Listen permissions.

## What a person can do

```mermaid
flowchart LR
  Run[Run receipt walkthrough] --> Copy[Copy receipt attempt ID]
  Copy --> Search[Search all API logs]
  Search --> Read[Read state and recipient address]
```

For the successful walkthrough receipt, look for `Accepted`, `Delivered` for the To address and `Bounced` for the Cc address. The rejected send has its own attempt ID and a `Failed` entry.

## When things go wrong

All APIs share the subscription, so check each instance. If an entry is missing, inspect publisher and listener errors and retrieve the audit from the API that handled the request. A broker redelivery may log the same change twice.
