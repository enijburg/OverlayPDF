using OverlayPDF.Domain;

namespace OverlayPDF.Application.GenerateMarkdownPdf;

/// <summary>The rendering port for the Markdown generation use case.</summary>
public interface IMarkdownPdfRenderer
{
    /// <summary>Renders standalone Markdown using the configured page size.</summary>
    void RenderStandalone(DocumentPath source, PdfOutput output, CancellationToken cancellationToken);

    /// <summary>Renders Markdown with first-page and continuation stationery.</summary>
    void RenderWithStationery(DocumentPath source, PdfOutput output, StationeryTemplates stationery, CancellationToken cancellationToken);
}
