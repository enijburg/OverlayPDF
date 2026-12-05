# OverlayPDF .NET library

Render Markdown to PDF, apply PDF stationery, compose ordered Markdown/PDF documents and validate template assets using a typed .NET 11 API. These preview packages use the repository's AGPLv3 license; iText and its add-ons have their own AGPL/commercial terms. Review [licensing](https://github.com/enijburg/OverlayPDF/blob/main/docs/library/LICENSING.md) before integrating them.

Install the `OverlayPDF.Library` package from your local validated feed. Its `OverlayPDF.Application` and `OverlayPDF.Domain` dependencies provide the typed commands and document values. The CLI is not required.

```csharp
using OverlayPDF;
using OverlayPDF.Domain;

var client = OverlayPdfClient.Create(new PdfOverlayOptions
{
    TemplateDirectory = "",
    FirstPageTemplate = "",
    ContinuationPageTemplate = "",
    DefaultFontFamily = "Helvetica"
});

client.GenerateMarkdown(new(
    DocumentInput.Create("report.md"),
    PdfOutput.Create("report.pdf", overwriteExisting: false)));
```

For dependency injection, call `services.AddOverlayPdf(options)` and resolve `OverlayPdfClient`. Rendering is synchronous, supports cooperative cancellation, and atomically publishes the output. Use independent clients for concurrent requests and distinct output paths. No appsettings file is loaded by the library.

See [library usage and local packaging](https://github.com/enijburg/OverlayPDF/blob/main/docs/library/USAGE.md), the [repository](https://github.com/enijburg/OverlayPDF), and the package's LICENSE.
