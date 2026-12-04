using iText.Kernel.Pdf;
using OverlayPDF.Domain;

namespace OverlayPDF.Utilities;

internal static class PdfPageGeometry
{
    internal static PageGeometry FromPage(PdfPage page)
    {
        var crop = page.GetCropBox();
        return PageGeometry.Create(crop.GetLeft(), crop.GetBottom(), crop.GetWidth(), crop.GetHeight(), page.GetRotation());
    }
}
