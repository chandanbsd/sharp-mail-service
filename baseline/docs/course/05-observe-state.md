# Observe recorded state
covers: tracing a committed submission or delivery event to a subscription listener

## The flow

```mermaid
flowchart LR
  Submit[Submit receipt] --> Outcome[New persisted outcome]
  Callback[Record callback] --> Event[New recipient event]
  Outcome & Event --> Topic[email-state]
  Topic --> Listener[demo-listener] --> Logs[API log]
```

The [architecture overview](../architecture/README.md#key-flows) shows where the demo workflow hands a recorded change to the broker.

## Walkthrough

1. In `demo/SharpMail.Demo.Business/Services/AuditedEmailWorkflow.cs`, the submission branch checks `result.OutcomePersisted && !result.Reused`. A fresh completion publishes the attempt ID and status.
2. For callbacks, the workflow uses the supplied attempt ID or resolves a single match for the transport and provider message ID. Only a successful append publishes the recipient address and provider event ID with the delivery state.
3. In `demo/SharpMail.Demo.Api/Messaging/EmailStateBus.cs`, the sender serializes the event as JSON, sets the subject to the state and uses the attempt ID as the broker correlation ID.
4. In the same folder, `EmailStateListener.cs` runs as a hosted service. The instance that receives the message logs its attempt ID and state, adding the recipient address when present. Treat those logs as holding personal data.

## Alternatives and why this one

Polling the audit endpoint retrieves the stored history on demand. The subscription lets a running listener observe changes as the demo records them. The sender's error-handling comment explains why broker errors are logged independently after the audit commits.

## Pitfalls and failure modes

A crash between persistence and publication can leave a gap in the logs. Repeating the original call skips publication for an existing outcome or duplicate event. A repeated log entry can also come from broker redelivery.

## Practice

- Trace a failed SMTP submission with a persisted completion. Expect a `Failed` event keyed by the rejected attempt's ID.
- Trace a callback identified only by an ambiguous provider reference. Expect the lookup to return null and the workflow to skip publication.
