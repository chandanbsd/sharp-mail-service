# 00004 Template rendering
date: 2026-12-03

## End state

```mermaid
flowchart LR
    Cosmos[Cosmos template source package] --> Liquid[Liquid renderer package]
    Blob[Blob template source package] --> Liquid
    SQL[SQL template source package] --> Liquid
    Files[File template source package] --> Liquid
    Source[Razor files in application or class library] -->|Build compilation| Razor[Razor renderer package]
    Liquid --> Final[Final subject and HTML or text bodies]
    Razor --> Final
    External[Host rendered content] --> Final
    Final --> Submit[SharpMail submission]
```

- [ ] SharpMail provides separately consumable template-source packages for Cosmos DB, Azure Blob Storage, SQL, and files. Template storage is independent of email audit storage; hosts choose their own combination.
- [ ] Liquid templates can be loaded through any of those four sources, including templates maintained by an application's users in a database. Sources provide template content independently of rendering.
- [ ] The optional Liquid renderer uses Fluid, the existing Liquid engine, without requiring a filesystem root for every render. File templates retain a standard convention for subject and HTML and plain-text bodies.
- [ ] The optional Razor renderer uses Microsoft's Razor engine with `.cshtml` templates compiled during build or publish. Templates can belong to the application or a Razor Class Library and work from published assemblies without deployed source files.
- [ ] Both renderers produce a final subject and at least one body, with HTML and plain text supported together. Preview uses the same rendering behavior as preparing a message for submission.
- [ ] Rendering and source selection remain independent of submission. Hosts can submit externally rendered content without registering a renderer or template source. Rendering failures do not submit an email.
- [ ] Hosts can use Liquid and Razor in the same application and select the appropriate renderer explicitly.
- [ ] Examples and verification demonstrate the four Liquid sources, compiled Razor rendering, and submission of final content. Published Razor rendering is verified without source `.cshtml` files.
- [ ] The superseded `docs/design.md` and its overlap flag are removed, and references point to current baseline documentation.

## Arrival decisions

### D1. Standardize template sources in separate SharpMail packages
Why: Applications need a common way to retrieve templates from Cosmos, Blob, SQL, and files while choosing only the dependencies they need.
Not taken: Host-only loaders, because each application would have to recreate the same integrations. Storage-specific logic inside renderers, because retrieving templates and rendering them have separate responsibilities.

### D2. Support dynamic Liquid templates and compiled Razor files
Why: Liquid supports user-maintained template text from any source. Razor templates ship with the application and use Microsoft's build-time compilation, including Razor Class Libraries.
Not taken: Runtime compilation of database-supplied Razor, because the agreed Razor contract is application-shipped compiled templates. Requiring deployed Razor source files, because compiled assemblies satisfy the deployment requirement.

### D3. Keep rendering outside submission
Why: Final subject and bodies are the common input regardless of template language or source, and the existing submission path already supports that boundary.
Not taken: Selecting or executing a renderer within submission, because callers must also be able to submit content rendered elsewhere.

### D4. Retain Fluid for Liquid rendering
Why: The existing implementation already delegates Liquid interpretation to Fluid; the missing capability is independent template loading rather than a replacement language engine.
Not taken: A custom Liquid interpreter, because the existing engine already provides parsing and rendering.

## Settles

None.
