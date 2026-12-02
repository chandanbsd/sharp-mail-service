# 00002 Whitelist header templates

Date: 2026-12-02

## End state

```mermaid
flowchart LR
    R["Redirected message"] --> F["For each supplied body format"]
    F -->|Override file present| C["Render host Liquid template"]
    F -->|Override file absent| D["Render built-in Liquid template"]
    C --> B["Place rendered header above the body"]
    D --> B
```

- [ ] Redirected messages render the top portion of each supplied body using Liquid. HTML and plain text use separate templates. Ordinary delivery keeps the original body.
- [ ] The built-in header.html.liquid and header.txt.liquid show Original To, Original Cc, and Original Bcc in that order.
- [ ] A host can supply either or both files in a configured template directory. Each absent override falls back to the built-in template for that format.
- [ ] Both formats expose original_to, original_cc, and original_bcc as lists of the original email addresses in input order, including empty lists. Authors can iterate over them or use Liquid’s join filter.
- [ ] A custom template controls the entire header and may omit any recipient list. Template output affects presentation only. Delivery uses the effective recipient whitelist.

## Arrival decisions

### D1. Let the host control the whole header

A host may want a QA header that shows only selected recipient roles. A mandatory recipient block below the custom text would prevent that choice. The built-in templates retain the full recipient information for hosts using the defaults.

## Settles

None.
