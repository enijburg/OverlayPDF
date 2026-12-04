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
    internal CancellationToken Token { get; private set; }

    public void RenderStandalone(DocumentPath source, PdfOutput output, CancellationToken cancellationToken) =>
        Record("markdown-standalone", source, output, null, cancellationToken);

    public void RenderWithStationery(DocumentPath source, PdfOutput output, StationeryTemplates stationery, CancellationToken cancellationToken) =>
        Record("markdown-with-stationery", source, output, stationery, cancellationToken);

    public void Stamp(DocumentPath source, PdfOutput output, StationeryTemplates stationery, CancellationToken cancellationToken) =>
        Record("stamp", source, output, stationery, cancellationToken);

    private void Record(string operation, DocumentPath source, PdfOutput output, StationeryTemplates? stationery, CancellationToken cancellationToken)
    {
        Token = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (Cancel)
            throw new OperationCanceledException(cancellationToken);

        Operation = operation;
        Source = source;
        Output = output;
        Stationery = stationery;
    }
}
