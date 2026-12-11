# Redirect mail to a test inbox
covers: receiving redirected email and inspecting its original recipient addresses

## What it is and why

A host can direct submissions to designated inboxes. Reviewers can inspect the message and see who would otherwise have received it.

## Who can use it

The host operator configures the recipient list and optional header files. Anyone submitting through that host uses its configuration.

## What a person can do

```mermaid
flowchart LR
  Configure[Set test inbox] --> Submit --> Inspect[Read header in test inbox]
```

Set `SharpMail:RecipientWhitelist:Mode` to `Redirect` and `SharpMail:RecipientWhitelist:Addresses` to an array such as `["qa@demo.invalid"]`. Submit a message and inspect its To list and bodies. The default headers disclose original To, Cc and Bcc addresses to the test inbox. To customize what reviewers see, set `SharpMail:RecipientWhitelist:HeaderTemplateDirectory` and supply a header for either body format. [Template walkthrough](../course/04-redirect.md)

## When things go wrong

A missing mode or malformed list stops the application at startup. An unusable header produces HTTP 500 in the demo before a new attempt is submitted. Check for bare email addresses and readable, valid Liquid. A missing override file uses its embedded default.
