# Preview a receipt
covers: rendering Liquid or compiled Razor templates into final message content

## The flow

```mermaid
flowchart LR
  Key[Key and model] --> Source[File, SQL, Blob or Cosmos source]
  Source --> Liquid
  Content[Supplied EmailTemplate] --> Liquid
  Key --> Razor[Compiled Razor views]
  Liquid & Razor --> Result[Validated TemplateRenderResult]
```

[System architecture and key flows](../architecture/README.md#key-flows)

## Walkthrough

The demo passes a key and string dictionary to Liquid. An `IEmailTemplateSource` returns an `EmailTemplate` containing subject and optional HTML/text strings. The file source reads `{key}/subject.liquid`, `body.html.liquid` and `body.txt.liquid` under its configured root. A missing subject means the template is absent.

`src/SharpMail.Renderer.Liquid/Extensions/LiquidServiceCollectionExtensions.cs` provides these registration alternatives:

```csharp
services.AddLiquidEmailTemplates(rootDirectory);
services.AddLiquidEmailTemplates(source);
services.AddLiquidEmailTemplates(); // supply EmailTemplate to the concrete renderer
```

Choose one registration. The source overload registers the source as a singleton. Liquid creates a fresh context for each part, sets the dictionary variables, and HTML-encodes substitutions only in the HTML body. It parses on each render; it does not cache source content.

The SQL source selects `Subject`, `HtmlBody` and `TextBody` from `SharpMailTemplates` with an `@templateKey` parameter. Its factory returns a new closed `DbConnection`; the source opens and disposes it. Blob reads `{key}.json`. Cosmos reads the escaped key as the item ID in the logical key's partition. Both JSON sources use `subject`, `htmlBody` and `textBody` fields. The host supplies clients and authors the content.

Razor uses MVC's compiled views, registered through `AddRazorEmailTemplates(templateAssemblies)`. `tests/SharpMail.Rendering.Templates` demonstrates a Razor SDK project with `AddRazorSupportForMvc` enabled and a `Microsoft.AspNetCore.App` framework reference. Views live under `/EmailTemplates/{key}/subject.cshtml`, `body.html.cshtml` and `body.txt.cshtml`.

Its HTML view declares the model with Razor's `@model` directive and accesses a dictionary value:

```cshtml
@model System.Collections.Generic.IReadOnlyDictionary<string, string>
<p>Hello @Model["name"]</p>
```

The subject and text examples use `@Html.Raw(Model["name"])` to avoid HTML encoding there. HTML views retain normal encoding. The concrete Razor renderer also accepts an object model. It creates an MVC view context without an incoming HTTP request or view-start page. It does not compile source strings at runtime.

Both concrete renderers can coexist. `ITemplateRenderer` is then ambiguous and resolving it fails, so inject the concrete type you mean. Both return `TemplateRenderResult`, accepted by submission just like content rendered outside SharpMail.

## Alternatives and why this one

Direct `EmailTemplate` content avoids a source lookup. Compiled Razor uses application assemblies instead of the Liquid source contract. Submission also accepts already-rendered content without either renderer registered; `tests/SharpMail.Rendering.Verification/Program.cs` verifies all three paths.

## Pitfalls and failure modes

Built-in sources reject empty key segments and characters other than lowercase ASCII letters, digits, hyphens and underscores. Liquid rejects missing variables, unknown filters and invalid syntax; each part has a 100,000-step budget. Cancellation is checked before and after rendering, rather than interrupting the template engine mid-render.

Missing templates, missing bodies and blank or multiline subjects fail. Trailing subject CR/LF is trimmed. An empty body is present; only null means absent. SQL requires unique keys. Blob returns null only for `BlobNotFound` 404; Cosmos returns null for 404. Other service failures propagate. Source adapters do not provision or update templates.

## Practice

1. Trace `Pat & Jo` through both engines. Expect HTML encoding in HTML and plain values in Liquid text or Razor text using `Html.Raw`.
2. Register Liquid and Razor and resolve `ITemplateRenderer`. Expect an ambiguity error; resolve `RazorEmailRenderer` to select Razor.
3. Remove both body parts. Expect final-content validation to reject the template.
