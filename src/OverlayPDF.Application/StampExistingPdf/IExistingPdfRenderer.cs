using OverlayPDF.Domain;

namespace OverlayPDF.Application.StampExistingPdf;

/// <summary>The rendering port for stamping existing PDFs.</summary>
public interface IExistingPdfRenderer
{
    /// <summary>Stamps stationery while preserving source document structures.</summary>
    void Stamp(DocumentPath source, PdfOutput output, StationeryTemplates stationery, CancellationToken cancellationToken);
}
