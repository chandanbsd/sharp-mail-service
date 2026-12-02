# Redirect a submission to a test inbox
covers: routing a finalized message to configured recipients and rendering its original addresses into the body

## The flow

```mermaid
flowchart LR
  Input[Validated input] --> Recipients[Replace envelope recipients]
  Recipients --> Bodies[Render headers for present bodies]
  Bodies --> Snapshot[Store outgoing message]
  Snapshot --> Adapter[Send outgoing message]
```

[Submission sequence](../architecture/README.md#key-flows)

## Walkthrough

Supply an indexed list in the host configuration. Each entry is a bare email address. The submission service puts these addresses in To, clears Cc and Bcc, and leaves the subject intact.

```json
{"SharpMail":{"RecipientWhitelist":["qa@demo.invalid"]}}
```

Core chooses a template independently for each body present. It looks for `header.html.liquid` and `header.txt.liquid` under `SharpMail:WhitelistHeaderTemplateDirectory`, then uses the embedded counterpart when a file is missing. Each template receives arrays of original addresses in input order. For example, the embedded text header in `src/SharpMail.Core/Templates/header.txt.liquid` includes this line.

```liquid
Original To: {{ original_to | join: ", " }}
```

Core prefixes the text body. In HTML it inserts the rendered header after the opening body tag, or at the beginning of a fragment. Variable output is HTML-encoded for the HTML header. A missing body stays absent.

## Alternatives and why this one

Omitting the whitelist preserves the submitted recipients and content. Configuring it sends one message to the listed recipients. The embedded templates show original To, Cc and Bcc to everyone receiving the redirected message. Hosts can omit an address group from their overrides.

## Pitfalls and failure modes

A scalar whitelist, an invalid address or a header that fails to render prevents a new attempt from reaching storage or the sender. A matching retry still returns the original attempt if the current configuration fails. Changed input under the same ID conflicts.

## Practice

1. Override only the text template and submit both bodies. Expect custom text and the embedded HTML header.
2. Submit a text-only message, then change the whitelist and retry with identical input. Expect the recorded attempt and one adapter invocation.
