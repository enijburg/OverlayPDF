using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Domain;

namespace OverlayPDF.Tests.Shared.Application;

internal sealed class RecordingRenderer : IMarkdownPdfRenderer, IExistingPdfRenderer
{
    internal string? Operation { get; private set; }
    internal DocumentPath? Source { get; private set; }
    internal PdfOutput? Output { get; private set; }
    internal StationeryTemplates? Stationery { get; private set; }
    internal bool Cancel { get; init; }

    public void RenderStandalone(DocumentPath source, PdfOutput output) =>
        Record("markdown-standalone", source, output, null);

    public void RenderWithStationery(DocumentPath source, PdfOutput output, StationeryTemplates stationery) =>
        Record("markdown-with-stationery", source, output, stationery);

    public void Stamp(DocumentPath source, PdfOutput output, StationeryTemplates stationery) =>
        Record("stamp", source, output, stationery);

    private void Record(string operation, DocumentPath source, PdfOutput output, StationeryTemplates? stationery)
    {
        if (Cancel)
            throw new OperationCanceledException();

        Operation = operation;
        Source = source;
        Output = output;
        Stationery = stationery;
    }
}
