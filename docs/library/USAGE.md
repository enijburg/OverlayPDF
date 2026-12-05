# Using OverlayPDF as a .NET library

## Build and validate the local packages

From a clean committed checkout with the .NET SDK in global.json and PowerShell 7:

```powershell
./scripts/Build-LibraryPackages.ps1 -OutputDirectory artifacts/packages/1.0.0
```

The default version is read from the repository's `Version.props`; an explicit `-Version` overrides it for the entire local package set. The output must be new or empty. The script creates three aligned .NET 11 packages and their portable PDB symbol packages:

| NuGet package | Assembly | Responsibility |
| --- | --- | --- |
| OverlayPDF.Library | OverlayPDF.Infrastructure.dll | Rendering client, DI, options and native renderers |
| OverlayPDF.Application | OverlayPDF.Application.dll | Typed use-case commands and rendering ports |
| OverlayPDF.Domain | OverlayPDF.Domain.dll | Document inputs, output policy, stationery and geometry |

Reference OverlayPDF.Library only; NuGet resolves the other two. Preserve the package set as one version. A fresh consumer outside the repository restores packages via an isolated cache and source mapping, validates the resolved dependency inventory, and executes generation, stamping, composition, template preflight, cancellation and no-overwrite checks. The output also includes the exact committed corresponding-source ZIP and revision identifier. No remote package upload occurs.

Add the local folder as a NuGet package source in your consuming application's NuGet.Config. Keep NuGet.org (or an approved mirror) for third-party dependencies. Use package source mapping so OverlayPDF.* comes only from the intended feed.

```xml
<PackageReference Include="OverlayPDF.Library" Version="1.0.0" />
```

## Direct API

```csharp
using OverlayPDF;
using OverlayPDF.Domain;

var options = new PdfOverlayOptions
{
    TemplateDirectory = "",
    FirstPageTemplate = "",
    ContinuationPageTemplate = "",
    DefaultFontFamily = "Helvetica",
    AddPageNumbers = true,
    NumberFirstPage = true,
    Metadata = new() { Title = "Report", WriteXmp = true }
};

var client = OverlayPdfClient.Create(options);
using var cancellation = new CancellationTokenSource();
var token = cancellation.Token;

var markdown = DocumentInput.Create("report.md");
client.GenerateMarkdown(new(markdown, PdfOutput.Create("report.pdf", false)), token);

var stationery = new StationeryTemplates(
    DocumentPath.Create("first-page.pdf"),
    DocumentPath.Create("continuation.pdf"));

var geometry = client.ValidateTemplate(stationery, token);
client.GenerateMarkdown(new(markdown, PdfOutput.Create("branded.pdf", false), stationery), token);
client.StampPdf(new(DocumentInput.Create("report.pdf"), PdfOutput.Create("stamped.pdf", false), stationery), token);
client.Compose(new([markdown, DocumentInput.Create("report.pdf")],
    PdfOutput.Create("combined.pdf", false)), token);
```

Paths are explicit, normalized file locations. The client does not read CLI arguments or appsettings. Supply stationery paths in each typed command; the template-directory option is also used to locate a configuration-owned stylesheet or conventional font directory. Prefer absolute paths for host services. The client snapshots nested settings when created; subsequent changes to the caller's DTO do not change that client's configuration.

## Dependency injection

Use the .NET 11 dependency injection APIs in the consuming application, optionally through a generic host. The abstraction and options assemblies are supplied by the target framework; do not add redundant explicit package references for these assemblies. The full logging and DI implementations are separate NuGet packages, not part of the .NET 11 base shared framework. OverlayPDF.Library aligns iText's legacy logging dependency to Microsoft.Extensions.Logging 11.0.0, which transitively resolves Microsoft.Extensions.DependencyInjection 11.0.0 or later. No consumer-specific compatibility override is needed; package validation checks the resolved implementation versions and compiles the consumer without extra Microsoft.Extensions references.

```csharp
using Microsoft.Extensions.DependencyInjection;
using OverlayPDF;

ServiceCollection services = new();
services.AddOverlayPdf(options);
using var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<OverlayPdfClient>();
```

The registration uses existing logging if configured, otherwise a null logging factory. Register once per service collection. The options snapshot is shared as read-only configuration; do not mutate a resolved IOptions<PdfOverlayOptions>. Clients and handlers are transient. Prefer a separate client for each concurrent operation, with distinct source/output assets. The direct factory optionally accepts a caller-owned ILoggerFactory; it neither starts a host nor disposes the factory.

## Contract

The supported integration facade uses the existing GenerateMarkdownPdfCommand, StampExistingPdfCommand, ComposeDocumentsCommand, DocumentInput, PdfOutput and StationeryTemplates types. It exposes no iText or Markdig types through the client facade. Existing lower-level renderer types remain available for source compatibility, but are not the recommended integration surface.

Calls are synchronous. Cancellation propagates as OperationCanceledException with the supplied token, not a CLI exit code. Publication failures propagate as OutputPublicationException; invalid settings, source documents and unsupported document structures propagate their underlying validation/processing exceptions. No output is published on a failed or cancelled render before the publication boundary. A successful atomic rename is successful even if cancellation arrives immediately afterward. Existing source and output protections remain subject to the documented filesystem limitations.

The first stable API candidate targets .NET 11 only. The documented OverlayPdfClient facade and typed commands are the intended stable integration boundary for v1.0.0; the version remains unpublished until approval. Lower-level renderer and diagnostic internals are not a separate stable contract. No async/stream API, dependency isolation, universal thread-safety guarantee or Native AOT support is added. See [licensing](LICENSING.md) before distribution.
