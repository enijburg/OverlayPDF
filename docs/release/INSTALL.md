# OverlayPDF distribution

## Native framework-dependent archives

Use the archive for your operating system and x64 architecture. Install the .NET 11 runtime if it is not already available. Extract into a directory you control; preserve the layout of all files. On Linux, extract the tar.gz with tar to retain executable permissions. On Windows, extract the ZIP.

```powershell
.\OverlayPDF.exe --version
.\OverlayPDF.exe --help
.\OverlayPDF.exe --no-template -o report.pdf report.md
```

```sh
./OverlayPDF --version
./OverlayPDF --help
./OverlayPDF --no-template -o report.pdf report.md
```

The included default appsettings retains the repository's example stationery entries, which reference user-supplied files. Use `--no-template` for standalone rendering and `--config /path/to/your.json` for custom configurations. Copy the schema and reusable templates as required. Validate selected assets before production use:

```sh
./OverlayPDF --validate-templates --no-template
./OverlayPDF --validate-templates --config /path/to/your.json
```

The archive also contains example configurations and Markdown files. From the extracted archive root, on Linux:

```sh
./OverlayPDF --no-template --config examples/templates/standalone.json -o example-report.pdf examples/templates/report.md
./OverlayPDF --no-template --config examples/templates/stationery.json -o examples/templates/first-page.pdf examples/templates/stationery-first.md
./OverlayPDF --no-template --config examples/templates/stationery.json -o examples/templates/continuation-page.pdf examples/templates/stationery-continuation.md
./OverlayPDF --validate-templates --config examples/templates/stationery.json
./OverlayPDF --template example --config examples/templates/stationery.json -o example-branded-report.pdf examples/templates/report.md
```

On Windows use `./OverlayPDF.exe` in the same commands.

## .NET tool

Install from a reviewed local feed using your configured NuGet source mapping and a compatible .NET 11 SDK.

```powershell
dotnet tool install --global OverlayPDF.Tool --version VERSION --add-source PATH_TO_FEED
overlaypdf --version
overlaypdf --help
overlaypdf --no-template -o report.pdf report.md
dotnet tool uninstall --global OverlayPDF.Tool
```

Alternatively use `--tool-path PATH` rather than `--global` to install into a dedicated directory. Custom configuration should be kept outside the tool installation directory.

## Integrity and licensing

Verify downloaded files against the release manifest and SHA-256 checksums from a trusted source. Hashes detect corruption or mismatches; they do not establish authorship without an independently trusted manifest. The local packaging workflow is unsigned and does not publish to any external feed.

OverlayPDF is AGPLv3. iText and pdfHTML are AGPL/commercial dual licensed. Review the supplied license text, licensing notes, dependency inventory and available upstream notices together with the corresponding-source archive. Additional transitive notices and source obligations may apply. The artifacts produced by local builds are release candidates pending license and release review, not a declaration that all downstream distribution is permitted.
