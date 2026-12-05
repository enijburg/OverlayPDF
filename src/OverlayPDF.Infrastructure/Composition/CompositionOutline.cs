using iText.Kernel.Pdf.Navigation;

namespace OverlayPDF.Composition;

internal sealed record CompositionOutline(
    string Title,
    int? ContentPage,
    PdfDestination? Destination,
    string? ExternalUri,
    IReadOnlyList<CompositionOutline> Children,
    bool Open = true);
