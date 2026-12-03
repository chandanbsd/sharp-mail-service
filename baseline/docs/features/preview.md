# Receipt preview
covers: inspect final content from Liquid or compiled Razor before submission

## What it is and why

Inspect a subject and both body variants before submission.

## Who can use it

Anyone with access to the demo API can preview its file-backed Liquid receipt. Host developers can also render Liquid from supplied content, files, SQL, Blob or Cosmos, or use compiled Razor templates.

## What a person can do

```mermaid
flowchart LR
  SelectTemplate --> SupplyModel --> InspectPreview
```

Send POST `/preview` with the `orders/receipt` key and its model. Read `subject`, `htmlBody` and `textBody` from the response. Preview does not send mail or create an audit attempt.

Host integrations can choose Liquid or Razor and inspect the same result shape. Either body may be absent. The demo endpoint remains configured for Liquid files; it has no template-engine selector. See the [rendering walkthrough](../course/01-preview.md).

## When things go wrong

A 400 response describes an invalid template or model. Check the key and supply the variables used by the template.
