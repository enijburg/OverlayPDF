# Template authoring examples

All commands below are run from the repository root after publishing the CLI.

```powershell
dotnet publish src/OverlayPDF/OverlayPDF.csproj -c Release --self-contained false -o artifacts/publish
$cli = "artifacts/publish/OverlayPDF.dll"
dotnet $cli --validate-templates --config examples/templates/standalone.json
dotnet $cli --no-template --config examples/templates/standalone.json -o artifacts/example-report.pdf examples/templates/report.md
```

The standalone example includes typography, a linked table of contents, continuous page numbers, stylesheet overrides, metadata, a sequence diagram and an unsigned native signature field.

## Stationery

The branded example intentionally uses local stationery PDFs, not private or binary files checked into Git. Generate the example one-page stationery files (or supply your own compatible first and continuation PDFs) before validating the complete configuration:

```powershell
dotnet $cli --no-template --config examples/templates/stationery.json -o examples/templates/first-page.pdf examples/templates/stationery-first.md
dotnet $cli --no-template --config examples/templates/stationery.json -o examples/templates/continuation-page.pdf examples/templates/stationery-continuation.md
dotnet $cli --validate-templates --config examples/templates/stationery.json
dotnet $cli --template example --config examples/templates/stationery.json -o artifacts/example-branded-report.pdf examples/templates/report.md
```

The sample stationery is intentionally minimal. Replace the two generated PDFs with your own one-page, matching, unrotated stationery. Adjust the reserved header/footer margins to match the actual artwork. Template validation cannot determine whether stationery artwork overlaps content, whether every glyph has a font, or whether document-dependent resources and CSS render correctly; inspect a representative rendered PDF.

The JSON examples reference the repository's [editor schema](../../src/OverlayPDF/overlaypdf.schema.json). If you copy them elsewhere, adjust the schema reference and asset paths. Generated PDFs are local artifacts, not source fixtures.
