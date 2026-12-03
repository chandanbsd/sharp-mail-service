# 00003 Email state events

2026-12-02

## End state

```mermaid
flowchart LR
    S[Sender adapter] -->|SDK outcome| A[Submission audit]
    P[Simulated provider] -->|HTTP callback| W[Demo webhook]
    W -->|Recipient notification| R[Recipient delivery history]
    A -->|Accepted or Failed| T[Azure Service Bus topic]
    R -->|Delivered, Deferred, or Bounced| T
    T -->|Topic subscription| L[Demo listener logs email state]
```

- [ ] A recorded SDK acceptance produces an Accepted event directly, including when a REST adapter reports HTTP 202. A recorded submission failure produces a Failed event.
- [ ] The walkthrough demonstrates the HTTP webhook receiving a simulated provider callback and recording the affected recipient’s delivery state.
- [ ] A listener consumes events asynchronously from a Service Bus subscription. Its output identifies the attempt, the state, and the affected recipient for delivery events.
- [ ] The walkthrough shows Accepted followed by Bounced for the same attempt. Without a delivery callback, recipient delivery remains unconfirmed.
- [ ] Replaying an existing submission or an already recorded callback does not represent a new state change.

## Arrival decisions

### D1. Publish both submission outcomes and recipient events

Publishing both lets a listener follow an email from provider acceptance through a later recipient outcome. Submission outcomes alone would leave the listener unable to report a bounce.

### D2. Take acceptance directly from the sender adapter

The SDK response can establish acceptance during the original submission. Waiting for a webhook would omit that evidence for providers that only acknowledge submission in the send response.

### D3. Keep the HTTP endpoint as the webhook example

The walkthrough plays the provider and calls the endpoint. The Service Bus listener demonstrates how another application component can consume the resulting event asynchronously. Replacing the endpoint with the listener would remove the example of receiving a provider callback.

## Settles

None.
