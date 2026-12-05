# OverlayPDF command-line tool

Cross-platform .NET 11 PDF stationery, Markdown rendering and ordered PDF composition. The package is licensed under AGPLv3; iText and its add-ons have separate AGPL/commercial terms. Review [licensing](https://github.com/enijburg/OverlayPDF/blob/main/docs/library/LICENSING.md) and the release candidate's dependency notices before redistribution.

Install from a reviewed local release feed:

```powershell
dotnet tool install --global OverlayPDF.Tool --version VERSION --add-source PATH_TO_FEED
overlaypdf --version
overlaypdf --help
overlaypdf --no-template -o report.pdf report.md
```

Replace VERSION and PATH_TO_FEED with the intended package version and local feed. Use a NuGet configuration that maps OverlayPDF.* to the trusted feed. The tool requires the matching .NET 11 runtime; installation also requires a compatible SDK. Keep custom configuration and stationery outside the tool installation directory and use `--config`.

See the repository [installation and distribution guide](https://github.com/enijburg/OverlayPDF/blob/main/docs/release/INSTALL.md). No public package release is implied by a local package build.
