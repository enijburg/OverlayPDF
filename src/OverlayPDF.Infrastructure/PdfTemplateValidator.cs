using iText.Kernel.Pdf;
using OverlayPDF.Domain;
using OverlayPDF.Markdown;
using OverlayPDF.Utilities;

namespace OverlayPDF;

/// <summary>Read-only preflight checks for standalone or stationery-backed Markdown rendering.</summary>
public static class PdfTemplateValidator
{
    /// <summary>
    /// Validates layout, stationery compatibility, configured stylesheet text and explicit font-directory availability.
    /// No source document is converted and no output PDF is created.
    /// </summary>
    public static PageGeometry Validate(PdfOverlayOptions options, StationeryTemplates? stationery,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        var margins = options.ValidateLayout();
        var geometry = options.MarkdownLayout.ResolveStandaloneGeometry();

        if (stationery is { } pair)
        {
            geometry = ReadStationery(pair.First, "FirstPageTemplate", cancellationToken);
            var continuation = ReadStationery(pair.Continuation, "ContinuationPageTemplate", cancellationToken);
            if (geometry.Rotation != 0 || !geometry.Matches(continuation))
                throw new InvalidDataException("Markdown rendering requires unrotated first and continuation templates with matching dimensions.");
        }

        margins.ValidateForPage(geometry.Width, geometry.Height);
        cancellationToken.ThrowIfCancellationRequested();
        if (MarkdownStylesheet.ResolvePath(options) is { } stylesheet)
        {
            try
            {
                _ = MarkdownStylesheet.Read(stylesheet, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                throw new InvalidDataException($"StylesheetPath '{stylesheet}': {ex.Message}", ex);
            }
        }

        if (!string.IsNullOrEmpty(options.FontsDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(options.FontsDirectory))
                throw new InvalidDataException($"FontsDirectory '{options.FontsDirectory}' does not exist or is inaccessible.");
            // Open the enumeration to verify that the directory is readable, without loading every font.
            using var entries = Directory.EnumerateFileSystemEntries(options.FontsDirectory).GetEnumerator();
            _ = entries.MoveNext();
        }

        cancellationToken.ThrowIfCancellationRequested();
        return geometry;
    }

    private static PageGeometry ReadStationery(DocumentPath path, string setting, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var reader = new PdfReader(path.Value);
            using var document = new PdfDocument(reader);
            if (reader.IsEncrypted())
                throw new InvalidDataException("Encrypted stationery is not supported by template validation.");

            cancellationToken.ThrowIfCancellationRequested();
            return PdfStationeryTemplate.ReadGeometry(document);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            throw new InvalidDataException($"{setting} '{path.Value}': {ex.Message}", ex);
        }
    }
}
